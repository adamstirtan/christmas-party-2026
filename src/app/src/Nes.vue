<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { Controller, NES } from 'jsnes'
import { api, useAction, type Award, type NesHighScore } from './api'

type Mode = 'no-rom' | 'ready' | 'armed' | 'playing' | 'done'

const canvas = ref<HTMLCanvasElement>()
const mode = ref<Mode>('no-rom')
const romName = ref('')
const status = ref('Select a Super Mario Bros. 3 ROM to set up this station.')
const currentScore = ref(0)
const finalScore = ref(0)
const endReason = ref('')
const worldLevel = ref('World 1')
const lives = ref(0)
const timer = ref(0)
const scoreValid = ref(true)
const result = ref<Award>()
const highScores = ref<NesHighScore[]>([])
const { busy, error, run } = useAction()

const canStart = computed(() => romName.value.length > 0 && mode.value !== 'armed' && mode.value !== 'playing')
const challengeLength = 120
const elapsed = ref(0)
const peakScore = ref(0)
const bots = [
  { id: 'qualifier', name: 'Qualifier', difficulty: 'Easy', final: 10000 },
  { id: 'mora', name: 'Mora', difficulty: 'Medium', final: 24000 },
  { id: 'lucas', name: 'Lucas', difficulty: 'Hard', final: 42000 },
]
function botScore(bot: typeof bots[number], seconds: number) {
  const progress = Math.min(1, Math.max(0, seconds / challengeLength))
  let curve = progress
  if (bot.id === 'qualifier') curve = progress < 0.5 ? progress * 0.72 : 0.36 + (progress - 0.5) * 1.28
  if (bot.id === 'mora') curve = Math.pow(progress, 0.92)
  if (bot.id === 'lucas') curve = progress < 0.25 ? progress * 1.55 : progress < 0.8 ? 0.3875 + (progress - 0.25) * 0.72 : 0.7835 + (progress - 0.8) * 1.0825
  return Math.floor(bot.final * Math.min(1, curve) / 10) * 10
}
const racers = computed(() => [
  { id: 'you', name: 'You', difficulty: 'Player', score: peakScore.value, player: true },
  ...bots.map(bot => ({ ...bot, score: botScore(bot, elapsed.value), player: false })),
].sort((a, b) => b.score - a.score))
const playerRank = computed(() => racers.value.findIndex(racer => racer.player) + 1)
const leader = computed(() => racers.value[0])
const raceMax = computed(() => Math.max(42000, leader.value?.score ?? 0))
const clock = computed(() => {
  const remaining = Math.max(0, Math.ceil(challengeLength - elapsed.value))
  return `${Math.floor(remaining / 60)}:${String(remaining % 60).padStart(2, '0')}`
})
const announcement = computed(() => {
  if (mode.value === 'done') return playerRank.value === 1 ? 'Video Armageddon champion.' : `${leader.value?.name ?? 'Lucas'} takes the final.`
  if (mode.value !== 'playing') return 'Three rivals. One two-minute final.'
  return playerRank.value === 1 ? 'You lead the final.' : `${leader.value?.name ?? 'Lucas'} leads. Chase them down.`
})
const verdict = computed(() => finalScore.value > 42000 ? 'You beat Lucas. Video Armageddon champion.' : finalScore.value > 24000 ? 'You beat Mora. Lucas still owns the stage.' : finalScore.value > 10000 ? 'You cleared the qualifier. Mora is next.' : finalScore.value > 0 ? 'Score banked. Run it back?' : 'No score banked yet.')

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
let challengeStartedAt = 0
let armedAt = 0
let lastStartPulseAt = 0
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
    const request = db.transaction('rom', 'readonly').objectStore('rom').get('smb3')
    request.onsuccess = () => resolve(request.result as { name: string; data: ArrayBuffer } | undefined)
    request.onerror = () => reject(request.error)
  })
}

async function idbSet(name: string, data: ArrayBuffer) {
  const db = await openDb()
  return new Promise<void>((resolve, reject) => {
    const request = db.transaction('rom', 'readwrite').objectStore('rom').put({ name, data }, 'smb3')
    request.onsuccess = () => resolve()
    request.onerror = () => reject(request.error)
  })
}

async function idbDelete() {
  const db = await openDb()
  return new Promise<void>((resolve, reject) => {
    const request = db.transaction('rom', 'readwrite').objectStore('rom').delete('smb3')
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

function isSmb3Rom(bytes: Uint8Array) {
  const mapper = ((bytes[6] >> 4) | (bytes[7] & 0xf0))
  return isNesRom(bytes) && mapper === 4
}

async function loadRomBytes(data: ArrayBuffer, name: string, save = true) {
  const bytes = new Uint8Array(data)
  if (!isSmb3Rom(bytes)) throw new Error('That file does not look like a Super Mario Bros. 3 ROM.')
  romBytes = bytes
  ensureNes().loadROM(bytes)
  romName.value = name
  mode.value = 'ready'
  result.value = undefined
  finalScore.value = 0
  currentScore.value = 0
  peakScore.value = 0
  elapsed.value = 0
  saved = false
  status.value = 'ROM loaded on this device. Start the final when the player is ready.'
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
  peakScore.value = 0
  elapsed.value = 0
  endReason.value = ''
  challengeStartedAt = 0
  armedAt = performance.now()
  lastStartPulseAt = armedAt
  saved = false
  mode.value = 'armed'
  status.value = 'Starting the final. The 2:00 clock starts when the level begins.'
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
  finalScore.value = peakScore.value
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
  const scoreRaw = (mem[0x0715] << 16) | (mem[0x0716] << 8) | mem[0x0717]
  scoreValid.value = scoreRaw <= 999999
  if (scoreValid.value) {
    currentScore.value = scoreRaw * 10
    peakScore.value = Math.max(peakScore.value, currentScore.value)
  }
  const world = Math.min(8, mem[0x0727] + 1)
  worldLevel.value = `World ${world}`
  lives.value = mem[0x0736]
  const timerDigits = [0x05ee, 0x05ef, 0x05f0].map(address => mem[address])
  timer.value = timerDigits.every(digit => digit <= 9) ? timerDigits.reduce((total, digit) => total * 10 + digit, 0) : 0

  if (mode.value === 'armed') {
    const inLevel = timer.value > 0 && mem[0x070a] !== 0
    const mapSeen = mem[0x0079] !== 0 && mem[0x0079] !== 255 && mem[0x0075] !== 0
    if (inLevel) {
      challengeStartedAt = performance.now()
      elapsed.value = 0
      mode.value = 'playing'
      status.value = 'Final live. Two minutes for the highest score.'
    } else if (mapSeen) {
      status.value = 'On the map. Go right, up, then A into 1-1. The clock starts in the level.'
    } else if (performance.now() - lastStartPulseAt > 2000) {
      lastStartPulseAt = performance.now()
      startPulseFrame = frameCount + 5
      startReleaseFrame = frameCount + 15
    }
    return
  }
  if (mode.value !== 'playing') return
  elapsed.value = Math.min(challengeLength, (performance.now() - challengeStartedAt) / 1000)
  if (elapsed.value >= challengeLength) endRun('Time! Final scores are in')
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
      const response = await fetch(`${import.meta.env.BASE_URL}smb3.nes`)
      if (response.ok) {
        await loadRomBytes(await response.arrayBuffer(), 'Super Mario Bros. 3', false)
        return
      }
    } catch { /* Fall back to a ROM selected on this device. */ }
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
    <p class="eyebrow">Video Armageddon final</p>
    <h1>Super Mario Bros. 3 Score Race</h1>
    <p>Two minutes, three scripted rivals, and your best score saved to the party leaderboard. Beat the Qualifier, Mora, and Lucas if you can.</p>
    <p v-if="error" role="alert" class="error">{{ error }}</p>

    <label class="nes-file">Select the Super Mario Bros. 3 ROM file on this device
      <input type="file" accept=".nes,application/octet-stream" @change="onFileChange">
    </label>
    <p v-if="romName" class="nes-rom">Loaded: <strong>{{ romName }}</strong> <button class="secondary" type="button" :disabled="busy" @click="forgetRom">Forget ROM</button></p>

    <div class="wizard-stage" aria-label="Video Armageddon leaderboard">
      <div class="wizard-banner">
        <div class="power-glove" aria-label="Power Glove">
          <svg viewBox="0 0 64 64" role="img" aria-label="Power Glove"><path d="M22 58V28c0-3 5-3 5 0V16c0-3 5-3 5 0v10V12c0-3 5-3 5 0v14V16c0-3 5-3 5 0v18c5-4 9-2 8 3l-3 10c-2 7-8 11-15 11H22z"/><rect x="24" y="34" width="18" height="12" rx="2"/><circle cx="29" cy="40" r="1.8"/><circle cx="34" cy="40" r="1.8"/><circle cx="39" cy="40" r="1.8"/></svg>
          <span>Power Glove</span>
        </div>
        <div>
          <p class="wizard-title">VIDEO ARMAGEDDON</p>
          <p class="wizard-announcement">{{ announcement }}</p>
        </div>
        <div class="wizard-clock" aria-label="Challenge clock">{{ clock }}</div>
      </div>
      <div class="wizard-board">
        <div v-for="(racer, index) in racers" :key="racer.id" class="wizard-racer" :class="{ 'wizard-racer--you': racer.player }">
          <span class="wizard-rank">{{ index + 1 }}</span>
          <span class="wizard-name">{{ racer.name }}<small>{{ racer.difficulty }}</small></span>
          <span class="wizard-bar"><span :style="{ width: `${Math.min(100, racer.score / raceMax * 100)}%` }"></span></span>
          <strong>{{ racer.score.toLocaleString() }}</strong>
        </div>
      </div>
    </div>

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
          <p>Final place: <strong>{{ playerRank }} of 4</strong></p>
          <p v-if="result">{{ result.unchanged ? 'Your best NES score stands.' : `Saved. +${result.added} party points.` }}</p>
          <div class="actions rooftop-modal-actions">
            <button type="button" :disabled="!canStart || busy" @click="startChallenge">Play again</button>
          </div>
        </div>
      </div>
    </div>

    <div class="game-hud">
      <span>Score <strong>{{ currentScore.toLocaleString() }}</strong></span>
      <span>Race score <strong>{{ peakScore.toLocaleString() }}</strong></span>
      <span>{{ worldLevel }}</span>
      <span>Lives <strong>{{ lives }}</strong></span>
      <span>Clock <strong>{{ clock }}</strong></span>
    </div>
    <p role="status">{{ status }}</p>

    <div class="actions">
      <button type="button" :disabled="!canStart || busy" @click="startChallenge">Start final</button>
      <button v-if="mode === 'playing' || mode === 'armed'" class="secondary" type="button" @click="endRun('Run ended')">End run</button>
    </div>

    <p>Keyboard and gamepad work too: arrows move, X is A, Z is B, Enter is Start.</p>

    <section class="launch-high-scores">
      <h2>Video Armageddon high scores</h2>
      <p v-if="!highScores.length">No Video Armageddon high scores yet.</p>
      <div v-else class="launch-score-cards">
        <article v-for="entry in highScores" :key="`${entry.name}-${entry.score}`" class="launch-score-card">
          <h3>{{ entry.name }}</h3>
          <strong>{{ entry.score.toLocaleString() }}</strong>
        </article>
      </div>
    </section>
  </section>
</template>
