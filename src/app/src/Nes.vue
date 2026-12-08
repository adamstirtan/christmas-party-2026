<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { Pause, Play } from '@lucide/vue'
import { Controller, NES } from 'jsnes'
import { api, playerCandyCanes, useAction, type Award, type Board } from './api'

type Mode = 'no-rom' | 'ready' | 'armed' | 'playing' | 'done'

const canvas = ref<HTMLCanvasElement>()
const wrap = ref<HTMLElement>()
const fullscreen = ref(false)
const mode = ref<Mode>('no-rom')
const romName = ref('')
const status = ref('Loading Super Mario Bros. 3...')
const currentScore = ref(0)
const finalScore = ref(0)
const endReason = ref('')
const worldLevel = ref('World 1')
const lives = ref(0)
const timer = ref(0)
const scoreValid = ref(true)
const result = ref<Award>()
const highScores = ref<Board['nesHighScores']>([])
const audioState = ref('off')
const stickActive = ref(false)
const stickOrigin = ref({ x: 0, y: 0 })
const stickKnob = ref({ x: 0, y: 0 })
const stickDirs = ref<number[]>([])
const bButton = ref<HTMLElement>()
const aButton = ref<HTMLElement>()
const actionPressed = ref<number[]>([])
const { busy, error, run } = useAction()

const canStart = computed(() => romName.value.length > 0 && mode.value !== 'armed' && mode.value !== 'playing')
function enterFullscreen() {
  fullscreen.value = true
  void wrap.value?.requestFullscreen?.().catch(() => {})
}
function exitFullscreen() {
  stopEmulator()
  fullscreen.value = false
  if (document.fullscreenElement) void document.exitFullscreen().catch(() => {})
}
const challengeLength = 150
const elapsed = ref(0)
const peakScore = ref(0)
const bots = [
  { id: 'moira', name: 'Moira', difficulty: 'Easy', final: 10000 },
  { id: 'lucas', name: 'Lucas', difficulty: 'Medium', final: 17500 },
  { id: 'jimmy', name: 'Jimmy Woods', difficulty: 'Hard', final: 25000 },
]
function botScore(bot: typeof bots[number], seconds: number) {
  const progress = Math.min(1, Math.max(0, seconds / challengeLength))
  let curve = progress
  if (bot.id === 'moira') curve = progress < 0.5 ? progress * 0.72 : 0.36 + (progress - 0.5) * 1.28
  if (bot.id === 'lucas') curve = Math.pow(progress, 0.92)
  if (bot.id === 'jimmy') curve = progress < 0.25 ? progress * 1.55 : progress < 0.8 ? 0.3875 + (progress - 0.25) * 0.72 : 0.7835 + (progress - 0.8) * 1.0825
  return Math.floor(bot.final * Math.min(1, curve) / 10) * 10
}
const racers = computed(() => [
  { id: 'you', name: 'You', difficulty: 'Player', score: peakScore.value, player: true },
  ...bots.map(bot => ({ ...bot, score: botScore(bot, elapsed.value), player: false })),
].sort((a, b) => b.score - a.score))
const playerRank = computed(() => racers.value.findIndex(racer => racer.player) + 1)
const leader = computed(() => racers.value[0])
const raceMax = computed(() => Math.max(25000, leader.value?.score ?? 0))
const clock = computed(() => {
  const remaining = Math.max(0, Math.ceil(challengeLength - elapsed.value))
  return `${Math.floor(remaining / 60)}:${String(remaining % 60).padStart(2, '0')}`
})
const announcement = computed(() => {
  if (mode.value === 'done') return playerRank.value === 1 ? 'Video Armageddon champion.' : `${leader.value?.name ?? 'Jimmy Woods'} takes the final.`
  if (mode.value === 'armed') return 'Go right, up, then A into 1-1.'
  if (mode.value !== 'playing') return 'Three rivals. Highest score wins.'
  return playerRank.value === 1 ? 'You lead the final.' : `${leader.value?.name ?? 'Jimmy Woods'} leads. Chase them down.`
})
const verdict = computed(() => finalScore.value > 25000 ? 'You beat Jimmy Woods. Video Armageddon champion.' : finalScore.value > 17500 ? 'You beat Lucas. Jimmy Woods still owns the stage.' : finalScore.value > 10000 ? 'You beat Moira. Lucas is next.' : finalScore.value > 0 ? 'Score banked. Run it back?' : 'No score banked yet.')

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
let emulatorStopped = false
let audio: AudioContext | undefined
let gain: GainNode | undefined
let nextAudioTime = 0
let leftSamples: number[] = []
let rightSamples: number[] = []
let gamepadButtons = new Set<number>()
let nesSampleRate = 0
let activePointers = new Map<number, number>()

function ensureAudio() {
  if (!audio) {
    audio = new AudioContext()
    gain = audio.createGain()
    gain.gain.value = 0.45
    gain.connect(audio.destination)
    nextAudioTime = 0
    const nav = navigator as Navigator & { audioSession?: { type: string } }
    if (nav.audioSession) nav.audioSession.type = 'playback'
    const unlock = audio.createBufferSource()
    unlock.buffer = audio.createBuffer(1, 1, audio.sampleRate)
    unlock.connect(gain)
    unlock.start(0)
  }
  if (audio.state !== 'running') void audio.resume()
  audioState.value = audio.state
  return audio
}

function flushAudio() {
  if (!audio || !gain || audio.state !== 'running') {
    leftSamples = []
    rightSamples = []
    return
  }
  if (leftSamples.length === 0) return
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
  if (audio && audio.state !== 'running') void audio.resume()
  nes?.buttonDown(1, button as never)
}

let stickPointerId: number | undefined
let stickStartX = 0
let stickStartY = 0
let stickButtons = new Set<number>()

function setStickDirections(next: Set<number>) {
  for (const button of next) if (!stickButtons.has(button)) press(button)
  for (const button of stickButtons) if (!next.has(button)) release(button)
  stickButtons = next
  stickDirs.value = [...next]
}

function stickVector(event: PointerEvent) {
  const dx = event.clientX - stickStartX
  const dy = event.clientY - stickStartY
  const radius = 68
  const distance = Math.hypot(dx, dy)
  const scale = distance > radius ? radius / distance : 1
  stickKnob.value = { x: dx * scale, y: dy * scale }
  const next = new Set<number>()
  if (distance >= 26) {
    const nx = dx / radius
    const ny = dy / radius
    if (nx < -0.38) next.add(Controller.BUTTON_LEFT)
    if (nx > 0.38) next.add(Controller.BUTTON_RIGHT)
    if (ny < -0.38) next.add(Controller.BUTTON_UP)
    if (ny > 0.38) next.add(Controller.BUTTON_DOWN)
  }
  setStickDirections(next)
}

function stickDown(event: PointerEvent) {
  ensureAudio()
  if (stickPointerId !== undefined) return
  const target = event.currentTarget as HTMLElement
  try { target.setPointerCapture(event.pointerId) } catch { /* Pointer capture is best-effort on iOS. */ }
  const rect = target.getBoundingClientRect()
  stickPointerId = event.pointerId
  stickStartX = event.clientX
  stickStartY = event.clientY
  stickOrigin.value = { x: event.clientX - rect.left, y: event.clientY - rect.top }
  stickKnob.value = { x: 0, y: 0 }
  stickActive.value = true
  setStickDirections(new Set())
}

function stickMove(event: PointerEvent) {
  if (event.pointerId !== stickPointerId) return
  stickVector(event)
}

function stickUp(event: PointerEvent) {
  if (event.pointerId !== stickPointerId) return
  stickPointerId = undefined
  stickActive.value = false
  stickKnob.value = { x: 0, y: 0 }
  setStickDirections(new Set())
}

function releaseAllButtons() {
  for (const button of [Controller.BUTTON_A, Controller.BUTTON_B, Controller.BUTTON_SELECT, Controller.BUTTON_START, Controller.BUTTON_UP, Controller.BUTTON_DOWN, Controller.BUTTON_LEFT, Controller.BUTTON_RIGHT]) release(button)
  activePointers.clear()
  actionPointers.clear()
  actionButtons.clear()
  actionPressed.value = []
  gamepadButtons.clear()
  stickPointerId = undefined
  stickActive.value = false
  stickKnob.value = { x: 0, y: 0 }
  stickButtons.clear()
  stickDirs.value = []
}

function touchPress(event: PointerEvent, button: number) {
  ensureAudio()
  const target = event.currentTarget as HTMLElement
  try { target.setPointerCapture(event.pointerId) } catch { /* Pointer capture is best-effort on iOS. */ }
  activePointers.set(event.pointerId, button)
  press(button)
}

function touchRelease(event: PointerEvent) {
  const button = activePointers.get(event.pointerId)
  if (button !== undefined) release(button)
  activePointers.delete(event.pointerId)
  stickUp(event)
  actionUp(event)
}

let actionPointers = new Map<number, Set<number>>()
let actionButtons = new Set<number>()

function buttonsAt(event: PointerEvent) {
  const next = new Set<number>()
  const b = bButton.value?.getBoundingClientRect()
  const a = aButton.value?.getBoundingClientRect()
  if (!b || !a) return next
  const pad = 12
  const inRect = (rect: DOMRect) => event.clientX >= rect.left - pad && event.clientX <= rect.right + pad && event.clientY >= rect.top - pad && event.clientY <= rect.bottom + pad
  if (inRect(b)) next.add(Controller.BUTTON_B)
  if (inRect(a)) next.add(Controller.BUTTON_A)
  if (!next.size) {
    const top = Math.min(b.top, a.top) - pad
    const bottom = Math.max(b.bottom, a.bottom) + pad
    if (event.clientY >= top && event.clientY <= bottom && event.clientX >= b.left && event.clientX <= a.right) {
      next.add(Controller.BUTTON_B)
      next.add(Controller.BUTTON_A)
    } else {
      const bCenter = (b.left + b.right) / 2
      const aCenter = (a.left + a.right) / 2
      next.add(Math.abs(event.clientX - bCenter) <= Math.abs(event.clientX - aCenter) ? Controller.BUTTON_B : Controller.BUTTON_A)
    }
  }
  return next
}

function syncActionButtons() {
  const next = new Set<number>()
  for (const buttons of actionPointers.values()) for (const button of buttons) next.add(button)
  for (const button of next) if (!actionButtons.has(button)) press(button)
  for (const button of actionButtons) if (!next.has(button)) release(button)
  actionButtons = next
  actionPressed.value = [...next]
}

function actionDown(event: PointerEvent) {
  ensureAudio()
  const target = event.currentTarget as HTMLElement
  try { target.setPointerCapture(event.pointerId) } catch { /* Pointer capture is best-effort on iOS. */ }
  actionPointers.set(event.pointerId, buttonsAt(event))
  syncActionButtons()
}

function actionMove(event: PointerEvent) {
  if (!actionPointers.has(event.pointerId)) return
  actionPointers.set(event.pointerId, buttonsAt(event))
  syncActionButtons()
}

function actionUp(event: PointerEvent) {
  if (!actionPointers.delete(event.pointerId)) return
  syncActionButtons()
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

function stopEmulator() {
  emulatorStopped = true
  releaseAllButtons()
  leftSamples = []
  rightSamples = []
  nextAudioTime = 0
  if (audio && audio.state === 'running') void audio.suspend()
}

function loop(time: number) {
  raf = requestAnimationFrame(loop)
  if (!nes || emulatorStopped) return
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

function ensureNes(sampleRate = audio?.sampleRate ?? 48000) {
  if (nes && nesSampleRate === sampleRate) return nes
  nes = new NES({
    sampleRate,
    onFrame: frameBuffer => { latestFrame = frameBuffer },
    onAudioSample: (left, right) => {
      if (audio?.state !== 'running') return
      leftSamples.push(left)
      rightSamples.push(right)
    },
  })
  nesSampleRate = sampleRate
  return nes
}

function isNesRom(bytes: Uint8Array) {
  return bytes.length > 16 && bytes[0] === 0x4e && bytes[1] === 0x45 && bytes[2] === 0x53 && bytes[3] === 0x1a
}

function isSmb3Rom(bytes: Uint8Array) {
  const mapper = ((bytes[6] >> 4) | (bytes[7] & 0xf0))
  return isNesRom(bytes) && mapper === 4
}

async function loadRomBytes(data: ArrayBuffer, name: string) {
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
  status.value = 'Game ready. Start the final when the player is ready.'
}

function startChallenge() {
  if (!romBytes) return
  emulatorStopped = false
  enterFullscreen()
  const context = ensureAudio()
  ensureNes(context.sampleRate)
  if (!nes) return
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
  status.value = 'Get to 1-1. The clock starts in the level.'
  releaseAllButtons()
  nes.loadROM(romBytes)
  releaseAllButtons()
  startPulseFrame = frameCount + 55
  startReleaseFrame = frameCount + 65
}

function saveScore(score: number) {
  return run(async () => {
    result.value = await api<Award>('attempts', { slug: 'nes', score })
    if (result.value.candyCaneAllowance !== undefined) playerCandyCanes.value = result.value.candyCaneAllowance
    await loadHighScores()
  })
}

function endRun(reason: string) {
  if (mode.value === 'done' || saved) return
  stopEmulator()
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
  audioState.value = audio?.state ?? 'off'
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
      status.value = ''
    } else if (mapSeen) {
      status.value = 'On the map. Go right, up, then A into 1-1.'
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
  try { highScores.value = await api<typeof highScores.value>('nes-high-scores') } catch { highScores.value = [] }
}

onMounted(() => {
  context = canvas.value?.getContext('2d') ?? undefined
  if (context) imageData = context.createImageData(256, 240)
  raf = requestAnimationFrame(loop)
  window.addEventListener('keydown', onKeyDown)
  window.addEventListener('keyup', onKeyUp)
  window.addEventListener('pointerup', touchRelease)
  window.addEventListener('pointercancel', touchRelease)
  window.addEventListener('blur', releaseAllButtons)
  void loadHighScores()
  void (async () => {
    try {
      const response = await fetch(`${import.meta.env.BASE_URL}smb3.nes`)
      if (!response.ok) throw new Error(`Could not load the game ROM (HTTP ${response.status}).`)
      await loadRomBytes(await response.arrayBuffer(), 'Super Mario Bros. 3')
    } catch (loadError) {
      status.value = loadError instanceof Error ? loadError.message : 'Could not load the game ROM.'
    }
  })()
})

onBeforeUnmount(() => {
  cancelAnimationFrame(raf)
  window.removeEventListener('keydown', onKeyDown)
  window.removeEventListener('keyup', onKeyUp)
  window.removeEventListener('pointerup', touchRelease)
  window.removeEventListener('pointercancel', touchRelease)
  window.removeEventListener('blur', releaseAllButtons)
  releaseAllButtons()
  void audio?.close()
})
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Video Armageddon final</p>
    <h1>The Wizard Challenge</h1>
    <p>Beat Moira, Lucas, and Jimmy Woods at Super Mario Bros. 3.</p>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
    <p v-if="!romName" role="status">{{ status }}</p>

    <Teleport to="body">
    <div ref="wrap" class="nes-wrap" :class="{ 'nes-wrap--fullscreen': fullscreen }" @touchstart.prevent @touchmove.prevent>
      <div v-if="mode === 'armed' || mode === 'playing' || mode === 'done'" class="wizard-stage nes-leaderboard" aria-label="Video Armageddon leaderboard">
        <div class="wizard-banner">
          <div>
            <p class="wizard-title">VIDEO ARMAGEDDON</p>
            <p class="wizard-announcement">{{ announcement }}</p>
          </div>
          <div class="wizard-clock" aria-label="Challenge clock">{{ clock }}</div>
        </div>
        <div class="wizard-board">
          <div v-for="(racer, index) in racers" :key="racer.id" class="wizard-racer" :class="{ 'wizard-racer--you': racer.player }">
            <span class="wizard-rank">{{ index + 1 }}</span>
            <span class="wizard-name">{{ racer.name }}</span>
            <span class="wizard-bar"><span :style="{ width: `${Math.min(100, racer.score / raceMax * 100)}%` }"></span></span>
            <strong>{{ racer.score.toLocaleString() }}</strong>
          </div>
        </div>
      </div>

      <div class="nes-screen-area">
        <canvas ref="canvas" class="nes-screen" width="256" height="240" role="img" aria-label="NES emulator screen"></canvas>
      </div>

      <div v-if="romName && mode !== 'done'" class="nes-deck" aria-label="NES touch controls">
        <div class="nes-stick" :class="{ 'nes-stick--active': stickActive }" aria-label="Virtual joystick" @pointerdown.prevent="stickDown" @pointermove.prevent="stickMove" @pointerup.prevent="stickUp" @pointercancel.prevent="stickUp" @lostpointercapture="stickUp" @contextmenu.prevent>
          <div class="nes-stick-base" :style="stickActive ? { left: `${stickOrigin.x}px`, top: `${stickOrigin.y}px` } : undefined">
            <span class="nes-stick-arrow nes-stick-arrow--up" :class="{ active: stickDirs.includes(Controller.BUTTON_UP) }">↑</span>
            <span class="nes-stick-arrow nes-stick-arrow--left" :class="{ active: stickDirs.includes(Controller.BUTTON_LEFT) }">←</span>
            <span class="nes-stick-arrow nes-stick-arrow--right" :class="{ active: stickDirs.includes(Controller.BUTTON_RIGHT) }">→</span>
            <span class="nes-stick-arrow nes-stick-arrow--down" :class="{ active: stickDirs.includes(Controller.BUTTON_DOWN) }">↓</span>
            <div class="nes-stick-knob" :style="{ transform: `translate(calc(-50% + ${stickKnob.x}px), calc(-50% + ${stickKnob.y}px))` }"></div>
          </div>
          <span v-if="!stickActive" class="nes-stick-hint">Swipe</span>
        </div>
        <div class="nes-deck-center">
          <button type="button" aria-label="Start / pause" @pointerdown.prevent="touchPress($event, Controller.BUTTON_START)" @pointerup.prevent="touchRelease($event)" @pointercancel.prevent="touchRelease($event)" @lostpointercapture="touchRelease($event)" @contextmenu.prevent><Pause aria-hidden="true" :size="18" :stroke-width="2" /></button>
        </div>
        <div class="nes-actions" @pointerdown.prevent="actionDown" @pointermove.prevent="actionMove" @pointerup.prevent="actionUp" @pointercancel.prevent="actionUp" @lostpointercapture="actionUp" @contextmenu.prevent>
          <button ref="bButton" type="button" :class="{ active: actionPressed.includes(Controller.BUTTON_B) }">B</button>
          <button ref="aButton" type="button" :class="{ active: actionPressed.includes(Controller.BUTTON_A) }">A</button>
        </div>
      </div>

      <div v-if="mode === 'done'" class="rooftop-modal" role="dialog" aria-modal="true" aria-labelledby="nes-result-title" @touchstart.stop @touchmove.stop>
        <div class="rooftop-modal-panel stack">
          <h2 id="nes-result-title">{{ endReason }}</h2>
          <img class="nes-lucas" src="/lucas-power-glove.jpg" alt="Lucas wearing the Power Glove" />
          <p class="rooftop-final-score">{{ finalScore.toLocaleString() }}</p>
          <p>{{ verdict }}</p>
          <p>Final place: <strong>{{ playerRank }} of 4</strong></p>
          <p v-if="result">{{ `Saved. +${result.added} party points.${result.unchanged ? ' Your best NES score stands.' : ''}` }}</p>
          <p v-if="result?.candyCanes">You earned a candy cane for the Christmas Movie Vote. You now have {{ result.candyCaneAllowance }} to spend.</p>
          <div class="actions rooftop-modal-actions">
            <button type="button" :disabled="!canStart || busy" @pointerdown.prevent="startChallenge"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Play again</button>
            <button class="secondary" type="button" @pointerdown.prevent="exitFullscreen">Done</button>
          </div>
        </div>
      </div>
    </div>
    </Teleport>

    <div v-if="romName && mode !== 'done'" class="actions nes-start-actions">
      <button v-if="canStart" type="button" :disabled="busy" @click="startChallenge"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Start game</button>
    </div>

    <section class="launch-high-scores">
      <h2>Video Armageddon high scores</h2>
      <p v-if="!highScores.length">No Video Armageddon high scores yet.</p>
      <ol v-else class="arcade-scores" role="list">
        <li v-for="(entry, index) in highScores.slice(0, 10)" :key="entry.name" :class="{ 'arcade-score--you': entry.isYou }"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ entry.name }} <span v-if="entry.isYou" class="arcade-you">You</span></strong><span class="arcade-score">{{ entry.score.toLocaleString() }}</span></li>
      </ol>
    </section>
  </section>
</template>
