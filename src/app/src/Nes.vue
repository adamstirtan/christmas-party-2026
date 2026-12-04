<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { Browser, Controller } from 'jsnes'
import { api, useAction, type Award, type NesHighScore } from './api'

type Mode = 'no-rom' | 'ready' | 'armed' | 'playing' | 'done'

const screen = ref<HTMLDivElement>()
const mode = ref<Mode>('no-rom')
const romName = ref('')
const status = ref('Select a Super Mario Bros. ROM to set up this station.')
const currentScore = ref(0)
const finalScore = ref(0)
const endReason = ref('')
const worldLevel = ref('1-1')
const lives = ref(0)
const timer = ref(0)
const scoreValid = ref(true)
const result = ref<Award>()
const highScores = ref<NesHighScore[]>([])
const { busy, error, run } = useAction()

const canStart = computed(() => romName.value.length > 0 && mode.value !== 'armed' && mode.value !== 'playing')
const verdict = computed(() => finalScore.value >= 10000 ? 'Coin-op royalty.' : finalScore.value >= 5000 ? 'That is a serious 1-1.' : finalScore.value > 0 ? 'Score banked. Run it back?' : 'No score banked yet.')

let browser: Browser | undefined
let pollTimer = 0
let pulseTimer = 0
let releaseTimer = 0
let maxLives = 0
let saved = false

function openDb() {
  return new Promise<IDBDatabase>((resolve, reject) => {
    const request = indexedDB.open('christmas-nes', 1)
    request.onupgradeneeded = () => request.result.createObjectStore('rom')
    request.onsuccess = () => resolve(request.result)
    request.onerror = () => reject(request.error)
  })
}

async function idbGet() {
  const db = await openDb()
  return new Promise<{ name: string; data: ArrayBuffer } | undefined>((resolve, reject) => {
    const request = db.transaction('rom', 'readonly').objectStore('rom').get('smb')
    request.onsuccess = () => resolve(request.result as { name: string; data: ArrayBuffer } | undefined)
    request.onerror = () => reject(request.error)
  })
}

async function idbSet(name: string, data: ArrayBuffer) {
  const db = await openDb()
  return new Promise<void>((resolve, reject) => {
    const request = db.transaction('rom', 'readwrite').objectStore('rom').put({ name, data }, 'smb')
    request.onsuccess = () => resolve()
    request.onerror = () => reject(request.error)
  })
}

async function idbDelete() {
  const db = await openDb()
  return new Promise<void>((resolve, reject) => {
    const request = db.transaction('rom', 'readwrite').objectStore('rom').delete('smb')
    request.onsuccess = () => resolve()
    request.onerror = () => reject(request.error)
  })
}

function ensureBrowser() {
  if (browser || !screen.value) return browser
  browser = new Browser({ container: screen.value, onError: cause => { status.value = cause.message } })
  return browser
}

function isNesRom(bytes: Uint8Array) {
  return bytes.length > 16 && bytes[0] === 0x4e && bytes[1] === 0x45 && bytes[2] === 0x53 && bytes[3] === 0x1a
}

async function loadRomBytes(data: ArrayBuffer, name: string, save = true) {
  const bytes = new Uint8Array(data)
  if (!isNesRom(bytes)) throw new Error('That file does not look like a .nes ROM.')
  const active = ensureBrowser()
  if (!active) throw new Error('The emulator screen is not ready yet.')
  ;(active as unknown as { loadROM(data: Uint8Array): void }).loadROM(bytes)
  romName.value = name
  mode.value = 'ready'
  result.value = undefined
  finalScore.value = 0
  currentScore.value = 0
  saved = false
  status.value = 'ROM loaded on this device. Start the challenge when the player is ready.'
  if (save) await idbSet(name, data)
}

async function onFileChange(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  if (!file) return
  await run(async () => { await loadRomBytes(await file.arrayBuffer(), file.name) })
  input.value = ''
}

async function forgetRom() {
  await run(async () => {
    await idbDelete()
    browser?.destroy()
    browser = undefined
    if (screen.value) screen.value.innerHTML = ''
    romName.value = ''
    mode.value = 'no-rom'
    status.value = 'ROM removed from this device.'
  })
}

function press(button: number) {
  browser?.nes.buttonDown(1, button as never)
}

function release(button: number) {
  browser?.nes.buttonUp(1, button as never)
}

function startChallenge() {
  if (!browser || !romName.value) return
  result.value = undefined
  finalScore.value = 0
  currentScore.value = 0
  endReason.value = ''
  maxLives = 0
  saved = false
  mode.value = 'armed'
  status.value = 'Starting World 1-1...'
  browser.nes.reset()
  browser.start()
  window.clearTimeout(pulseTimer)
  window.clearTimeout(releaseTimer)
  pulseTimer = window.setTimeout(() => {
    press(Controller.BUTTON_START)
    releaseTimer = window.setTimeout(() => release(Controller.BUTTON_START), 160)
  }, 700)
}

function saveScore(score: number) {
  return run(async () => {
    result.value = await api<Award>('attempts', { slug: 'nes', score })
    await loadHighScores()
  })
}

function endRun(reason: string) {
  if (mode.value === 'done' || saved) return
  saved = true
  finalScore.value = currentScore.value
  endReason.value = reason
  mode.value = 'done'
  browser?.stop()
  if (!scoreValid.value) {
    status.value = 'The score could not be read from this ROM, so nothing was saved.'
    return
  }
  status.value = `${reason}. Saving the high score...`
  void saveScore(finalScore.value)
}

function readState() {
  if (!browser) return
  const mem = (browser.nes as unknown as { cpu?: { mem?: Uint8Array } }).cpu?.mem
  if (!mem) return
  const digits = [0x07dd, 0x07de, 0x07df, 0x07e0, 0x07e1, 0x07e2].map(address => mem[address])
  scoreValid.value = digits.every(digit => digit <= 9)
  if (scoreValid.value) currentScore.value = digits.reduce((total, digit) => total * 10 + digit, 0)
  const world = mem[0x075f] + 1
  const level = mem[0x0760] + 1
  worldLevel.value = `${world}-${level}`
  lives.value = mem[0x075a]
  const timerDigits = [0x07f8, 0x07f9, 0x07fa].map(address => mem[address])
  timer.value = timerDigits.every(digit => digit <= 9) ? timerDigits.reduce((total, digit) => total * 10 + digit, 0) : 0

  if (mode.value === 'armed' && world === 1 && level === 1 && timer.value > 0) {
    maxLives = lives.value
    mode.value = 'playing'
    status.value = 'Run live. Finish 1-1 or lose a life to bank the score.'
    return
  }
  if (mode.value !== 'playing') return
  maxLives = Math.max(maxLives, lives.value)
  if (world !== 1 || level !== 1) endRun('Level complete')
  else if (lives.value < maxLives) endRun('Life lost')
  else if (mem[0x0759] !== 0) endRun('Time up')
}

async function loadHighScores() {
  try { highScores.value = await api<NesHighScore[]>('nes-high-scores') } catch { highScores.value = [] }
}

onMounted(() => {
  ensureBrowser()
  pollTimer = window.setInterval(readState, 100)
  void loadHighScores()
  void (async () => {
    try {
      const stored = await idbGet()
      if (stored) await loadRomBytes(stored.data, stored.name, false)
    } catch { /* The file picker still works if local storage is unavailable. */ }
  })()
})

onBeforeUnmount(() => {
  window.clearInterval(pollTimer)
  window.clearTimeout(pulseTimer)
  window.clearTimeout(releaseTimer)
  browser?.destroy()
})
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Retro score chase</p>
    <h1>NES 1-1 High Score</h1>
    <p>One life in World 1-1. The score is read from the game and saved to the party leaderboard when the level ends or a life is lost.</p>
    <p v-if="error" role="alert" class="error">{{ error }}</p>

    <label class="nes-file">Select the ROM file on this device
      <input type="file" accept=".nes,application/octet-stream" @change="onFileChange">
    </label>
    <p v-if="romName" class="nes-rom">Loaded: <strong>{{ romName }}</strong> <button class="secondary" type="button" :disabled="busy" @click="forgetRom">Forget ROM</button></p>

    <div class="nes-wrap">
      <div ref="screen" class="nes-screen" role="img" aria-label="NES emulator screen"></div>
      <div v-if="mode === 'done'" class="rooftop-modal" role="dialog" aria-modal="true" aria-labelledby="nes-result-title">
        <div class="rooftop-modal-panel stack">
          <h2 id="nes-result-title">{{ endReason }}</h2>
          <p class="rooftop-final-score">{{ finalScore.toLocaleString() }}</p>
          <p>{{ verdict }}</p>
          <p v-if="result">{{ result.unchanged ? 'Your best NES score stands.' : `Saved. +${result.added} party points.` }}</p>
          <div class="actions rooftop-modal-actions">
            <button type="button" :disabled="!canStart || busy" @click="startChallenge">Play again</button>
          </div>
        </div>
      </div>
    </div>

    <div class="game-hud">
      <span>Score <strong>{{ currentScore.toLocaleString() }}</strong></span>
      <span>World <strong>{{ worldLevel }}</strong></span>
      <span>Lives <strong>{{ lives }}</strong></span>
      <span>Time <strong>{{ timer }}</strong></span>
    </div>
    <p role="status">{{ status }}</p>

    <div class="actions">
      <button type="button" :disabled="!canStart || busy" @click="startChallenge">Start challenge</button>
      <button v-if="mode === 'playing' || mode === 'armed'" class="secondary" type="button" @click="endRun('Run ended')">End run</button>
    </div>

    <div class="nes-controls" aria-label="NES touch controls">
      <div class="nes-dpad">
        <button type="button" aria-label="Up" @pointerdown.prevent="press(Controller.BUTTON_UP)" @pointerup="release(Controller.BUTTON_UP)" @pointerleave="release(Controller.BUTTON_UP)" @pointercancel="release(Controller.BUTTON_UP)">↑</button>
        <button type="button" aria-label="Left" @pointerdown.prevent="press(Controller.BUTTON_LEFT)" @pointerup="release(Controller.BUTTON_LEFT)" @pointerleave="release(Controller.BUTTON_LEFT)" @pointercancel="release(Controller.BUTTON_LEFT)">←</button>
        <button type="button" aria-label="Right" @pointerdown.prevent="press(Controller.BUTTON_RIGHT)" @pointerup="release(Controller.BUTTON_RIGHT)" @pointerleave="release(Controller.BUTTON_RIGHT)" @pointercancel="release(Controller.BUTTON_RIGHT)">→</button>
        <button type="button" aria-label="Down" @pointerdown.prevent="press(Controller.BUTTON_DOWN)" @pointerup="release(Controller.BUTTON_DOWN)" @pointerleave="release(Controller.BUTTON_DOWN)" @pointercancel="release(Controller.BUTTON_DOWN)">↓</button>
      </div>
      <div class="nes-actions">
        <button type="button" @pointerdown.prevent="press(Controller.BUTTON_B)" @pointerup="release(Controller.BUTTON_B)" @pointerleave="release(Controller.BUTTON_B)" @pointercancel="release(Controller.BUTTON_B)">B</button>
        <button type="button" @pointerdown.prevent="press(Controller.BUTTON_A)" @pointerup="release(Controller.BUTTON_A)" @pointerleave="release(Controller.BUTTON_A)" @pointercancel="release(Controller.BUTTON_A)">A</button>
        <button class="secondary" type="button" @pointerdown.prevent="press(Controller.BUTTON_SELECT)" @pointerup="release(Controller.BUTTON_SELECT)" @pointerleave="release(Controller.BUTTON_SELECT)" @pointercancel="release(Controller.BUTTON_SELECT)">Select</button>
        <button class="secondary" type="button" @pointerdown.prevent="press(Controller.BUTTON_START)" @pointerup="release(Controller.BUTTON_START)" @pointerleave="release(Controller.BUTTON_START)" @pointercancel="release(Controller.BUTTON_START)">Start</button>
      </div>
    </div>
    <p>Keyboard and gamepad work too: arrows move, X is A, Z is B, Enter is Start.</p>

    <section class="launch-high-scores">
      <h2>NES high scores</h2>
      <p v-if="!highScores.length">No NES high scores yet.</p>
      <div v-else class="launch-score-cards">
        <article v-for="entry in highScores" :key="`${entry.name}-${entry.score}`" class="launch-score-card">
          <h3>{{ entry.name }}</h3>
          <strong>{{ entry.score.toLocaleString() }}</strong>
        </article>
      </div>
    </section>
  </section>
</template>
