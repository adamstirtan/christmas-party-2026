<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { Controller, NES } from 'jsnes'
import { api, useAction, type Award, type NesHighScore } from './api'

type Mode = 'no-rom' | 'ready' | 'armed' | 'playing' | 'done'

const canvas = ref<HTMLCanvasElement>()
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

const frameStep = 1000 / 60.098
let nes: NES | undefined
let romBytes: Uint8Array | undefined
let context: CanvasRenderingContext2D | undefined
let imageData: ImageData | undefined
let latestFrame: Uint32Array | undefined
let raf = 0
let lastTime = 0
let accumulator = 0
let frameCount = 0
let startPulseFrame = -1
let startReleaseFrame = -1
let maxLives = 0
let saved = false
let audio: AudioContext | undefined
let gain: GainNode | undefined
let nextAudioTime = 0
let leftSamples: number[] = []
let rightSamples: number[] = []
let gamepadButtons = new Set<number>()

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

function ensureAudio() {
  if (!audio) {
    audio = new AudioContext()
    gain = audio.createGain()
    gain.gain.value = 0.45
    gain.connect(audio.destination)
    nextAudioTime = 0
  }
  if (audio.state === 'suspended') void audio.resume()
  return audio
}

function flushAudio() {
  if (!audio || !gain || leftSamples.length === 0) return
  const length = leftSamples.length
  const buffer = audio.createBuffer(2, length, audio.sampleRate)
  buffer.copyToChannel(new Float32Array(leftSamples), 0)
  buffer.copyToChannel(new Float32Array(rightSamples), 1)
  leftSamples = []
  rightSamples = []
  const source = audio.createBufferSource()
  source.buffer = buffer
  source.connect(gain)
  const earliest = audio.currentTime + 0.03
  if (nextAudioTime < earliest || nextAudioTime > audio.currentTime + 0.3) nextAudioTime = earliest
  source.start(nextAudioTime)
  nextAudioTime += buffer.duration
}

function drawFrame() {
  if (!context || !imageData || !latestFrame) return
  const data = imageData.data
  for (let i = 0; i < latestFrame.length; i++) {
    const pixel = latestFrame[i]
    const offset = i * 4
    data[offset] = pixel & 0xff
    data[offset + 1] = (pixel >> 8) & 0xff
    data[offset + 2] = (pixel >> 16) & 0xff
    data[offset + 3] = 0xff
  }
  context.putImageData(imageData, 0, 0)
}

function press(button: number) {
  nes?.buttonDown(1, button as never)
}

function release(button: number) {
  nes?.buttonUp(1, button as never)
}

function pollGamepad() {
  if (!nes) return
  const pad = navigator.getGamepads?.().find(Boolean)
  const next = new Set<number>()
  if (pad) {
    const map: [number, number][] = [
      [0, Controller.BUTTON_A], [1, Controller.BUTTON_B], [8, Controller.BUTTON_SELECT], [9, Controller.BUTTON_START],
      [12, Controller.BUTTON_UP], [13, Controller.BUTTON_DOWN], [14, Controller.BUTTON_LEFT], [15, Controller.BUTTON_RIGHT],
    ]
    for (const [index, button] of map) if (pad.buttons[index]?.pressed) next.add(button)
    if ((pad.axes[0] ?? 0) < -0.45) next.add(Controller.BUTTON_LEFT)
    if ((pad.axes[0] ?? 0) > 0.45) next.add(Controller.BUTTON_RIGHT)
    if ((pad.axes[1] ?? 0) < -0.45) next.add(Controller.BUTTON_UP)
    if ((pad.axes[1] ?? 0) > 0.45) next.add(Controller.BUTTON_DOWN)
  }
  for (const button of next) if (!gamepadButtons.has(button)) press(button)
  for (const button of gamepadButtons) if (!next.has(button)) release(button)
  gamepadButtons = next
}

function loop(time: number) {
  raf = requestAnimationFrame(loop)
  if (!nes) return
  if (!lastTime) lastTime = time
  accumulator += Math.min(100, time - lastTime)
  lastTime = time
  let frames = 0
  while (accumulator >= frameStep && frames < 3) {
    pollGamepad()
    if (frameCount === startPulseFrame) press(Controller.BUTTON_START)
    if (frameCount === startReleaseFrame) release(Controller.BUTTON_START)
    nes.frame()
    flushAudio()
    frameCount++
    accumulator -= frameStep
    frames++
  }
  if (accumulator >= frameStep) accumulator = 0
  if (frames > 0) {
    drawFrame()
    readState()
  }
}

function ensureNes() {
  if (nes) return nes
  const sampleRate = ensureAudio().sampleRate
  nes = new NES({
    sampleRate,
    onFrame: frameBuffer => { latestFrame = frameBuffer },
    onAudioSample: (left, right) => { leftSamples.push(left); rightSamples.push(right) },
  })
  return nes
}

function isNesRom(bytes: Uint8Array) {
  return bytes.length > 16 && bytes[0] === 0x4e && bytes[1] === 0x45 && bytes[2] === 0x53 && bytes[3] === 0x1a
}

async function loadRomBytes(data: ArrayBuffer, name: string, save = true) {
  const bytes = new Uint8Array(data)
  if (!isNesRom(bytes)) throw new Error('That file does not look like a .nes ROM.')
  romBytes = bytes
  ensureNes().loadROM(bytes)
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
    romBytes = undefined
    nes = undefined
    romName.value = ''
    mode.value = 'no-rom'
    status.value = 'ROM removed from this device.'
    context?.clearRect(0, 0, 256, 240)
  })
}

function startChallenge() {
  if (!nes || !romBytes) return
  ensureAudio()
  result.value = undefined
  finalScore.value = 0
  currentScore.value = 0
  endReason.value = ''
  maxLives = 0
  saved = false
  mode.value = 'armed'
  status.value = 'Starting World 1-1...'
  nes.loadROM(romBytes)
  startPulseFrame = frameCount + 55
  startReleaseFrame = frameCount + 65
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
  if (!scoreValid.value) {
    status.value = 'The score could not be read from this ROM, so nothing was saved.'
    return
  }
  status.value = `${reason}. Saving the high score...`
  void saveScore(finalScore.value)
}

function readState() {
  if (!nes) return
  const mem = (nes as unknown as { cpu?: { mem?: Uint8Array } }).cpu?.mem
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

  if (mode.value === 'armed' && mem[0x0770] === 1 && world === 1 && level === 1 && timer.value > 0) {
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

function keyButton(event: KeyboardEvent) {
  return {
    ArrowUp: Controller.BUTTON_UP,
    ArrowDown: Controller.BUTTON_DOWN,
    ArrowLeft: Controller.BUTTON_LEFT,
    ArrowRight: Controller.BUTTON_RIGHT,
    KeyX: Controller.BUTTON_A,
    KeyZ: Controller.BUTTON_B,
    Enter: Controller.BUTTON_START,
    ShiftRight: Controller.BUTTON_SELECT,
    ControlRight: Controller.BUTTON_SELECT,
  }[event.code]
}

function onKeyDown(event: KeyboardEvent) {
  const button = keyButton(event)
  if (button === undefined) return
  event.preventDefault()
  ensureAudio()
  press(button)
}

function onKeyUp(event: KeyboardEvent) {
  const button = keyButton(event)
  if (button === undefined) return
  event.preventDefault()
  release(button)
}

async function loadHighScores() {
  try { highScores.value = await api<NesHighScore[]>('nes-high-scores') } catch { highScores.value = [] }
}

onMounted(() => {
  context = canvas.value?.getContext('2d') ?? undefined
  if (context) imageData = context.createImageData(256, 240)
  raf = requestAnimationFrame(loop)
  window.addEventListener('keydown', onKeyDown)
  window.addEventListener('keyup', onKeyUp)
  void loadHighScores()
  void (async () => {
    try {
      const stored = await idbGet()
      if (stored) await loadRomBytes(stored.data, stored.name, false)
    } catch { /* The file picker still works if local storage is unavailable. */ }
  })()
})

onBeforeUnmount(() => {
  cancelAnimationFrame(raf)
  window.removeEventListener('keydown', onKeyDown)
  window.removeEventListener('keyup', onKeyUp)
  void audio?.close()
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
      <canvas ref="canvas" class="nes-screen" width="256" height="240" role="img" aria-label="NES emulator screen"></canvas>
      <div v-if="romName && mode !== 'done'" class="nes-overlay" aria-label="NES touch controls">
        <div class="nes-overlay-top">
          <button type="button" @pointerdown.prevent="press(Controller.BUTTON_SELECT)" @pointerup="release(Controller.BUTTON_SELECT)" @pointerleave="release(Controller.BUTTON_SELECT)" @pointercancel="release(Controller.BUTTON_SELECT)" @contextmenu.prevent>Select</button>
          <button type="button" @pointerdown.prevent="press(Controller.BUTTON_START)" @pointerup="release(Controller.BUTTON_START)" @pointerleave="release(Controller.BUTTON_START)" @pointercancel="release(Controller.BUTTON_START)" @contextmenu.prevent>Start</button>
        </div>
        <div class="nes-dpad">
          <button type="button" aria-label="Up" @pointerdown.prevent="press(Controller.BUTTON_UP)" @pointerup="release(Controller.BUTTON_UP)" @pointerleave="release(Controller.BUTTON_UP)" @pointercancel="release(Controller.BUTTON_UP)" @contextmenu.prevent>↑</button>
          <button type="button" aria-label="Left" @pointerdown.prevent="press(Controller.BUTTON_LEFT)" @pointerup="release(Controller.BUTTON_LEFT)" @pointerleave="release(Controller.BUTTON_LEFT)" @pointercancel="release(Controller.BUTTON_LEFT)" @contextmenu.prevent>←</button>
          <button type="button" aria-label="Right" @pointerdown.prevent="press(Controller.BUTTON_RIGHT)" @pointerup="release(Controller.BUTTON_RIGHT)" @pointerleave="release(Controller.BUTTON_RIGHT)" @pointercancel="release(Controller.BUTTON_RIGHT)" @contextmenu.prevent>→</button>
          <button type="button" aria-label="Down" @pointerdown.prevent="press(Controller.BUTTON_DOWN)" @pointerup="release(Controller.BUTTON_DOWN)" @pointerleave="release(Controller.BUTTON_DOWN)" @pointercancel="release(Controller.BUTTON_DOWN)" @contextmenu.prevent>↓</button>
        </div>
        <div class="nes-actions">
          <button type="button" @pointerdown.prevent="press(Controller.BUTTON_B)" @pointerup="release(Controller.BUTTON_B)" @pointerleave="release(Controller.BUTTON_B)" @pointercancel="release(Controller.BUTTON_B)" @contextmenu.prevent>B</button>
          <button type="button" @pointerdown.prevent="press(Controller.BUTTON_A)" @pointerup="release(Controller.BUTTON_A)" @pointerleave="release(Controller.BUTTON_A)" @pointercancel="release(Controller.BUTTON_A)" @contextmenu.prevent>A</button>
        </div>
      </div>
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
