<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { Pause, Play } from '@lucide/vue'
import { Controller, NES } from 'jsnes'
import { api, useAction, type Award, type Board, type TetrisHighScore } from './api'

type Mode = 'loading' | 'ready' | 'armed' | 'playing' | 'done'

const canvas = ref<HTMLCanvasElement>()
const wrap = ref<HTMLElement>()
const fullscreen = ref(false)
const mode = ref<Mode>('loading')
const romReady = ref(false)
const status = ref('Loading Tetris...')
const lines = ref(0)
const score = ref(0)
const level = ref(0)
const finalLines = ref(0)
const finalScore = ref(0)
const endReason = ref('')
const result = ref<Award>()
const highScores = ref<Board['tetrisHighScores']>([])
const stickActive = ref(false)
const stickOrigin = ref({ x: 0, y: 0 })
const stickKnob = ref({ x: 0, y: 0 })
const stickDirs = ref<number[]>([])
const bButton = ref<HTMLElement>()
const aButton = ref<HTMLElement>()
const actionPressed = ref<number[]>([])
const { busy, error, run } = useAction()

const sprintLength = 120
const elapsed = ref(0)
const clock = computed(() => {
  const remaining = Math.max(0, Math.ceil(sprintLength - elapsed.value))
  return `${Math.floor(remaining / 60)}:${String(remaining % 60).padStart(2, '0')}`
})
const canStart = computed(() => romReady.value && mode.value !== 'armed' && mode.value !== 'playing')

function enterFullscreen() {
  fullscreen.value = true
  void wrap.value?.requestFullscreen?.().catch(() => {})
}
function exitFullscreen() {
  fullscreen.value = false
  if (document.fullscreenElement) void document.exitFullscreen().catch(() => {})
}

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
let sprintStartedAt = 0
let gameplayFrames = 0
let lastStartPulseAt = 0
let saved = false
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

const NES_PALETTE = [0x626262,0x001fb2,0x2404c8,0x5200b2,0x730076,0x800024,0x730b00,0x522800,0x244400,0x005700,0x005c00,0x005324,0x003c76,0x000000,0x000000,0x000000,0xababab,0x0d57ff,0x4b30ff,0x8a13ff,0xbc08d6,0xd21269,0xc72e00,0x9d5400,0x607b00,0x209800,0x00a300,0x009942,0x007db4,0x000000,0x000000,0x000000,0xffffff,0x53aeff,0x9085ff,0xd365ff,0xff57ff,0xff5dcf,0xff7757,0xfa9e00,0xbdc700,0x7ae700,0x43f611,0x26ef7e,0x2cd5f6,0x4e4e4e,0x000000,0x000000,0xffffff,0xb6e1ff,0xced1ff,0xe9c3ff,0xffbcff,0xffbdf4,0xffc6c3,0xffd59a,0xe9e681,0xcef481,0xb6fb9a,0xa9fac3,0xa9f0f4,0xb8b8b8,0x000000,0x000000]

function drawFrame() {
  if (!context || !imageData || !nes) return
  const ppu = (nes as unknown as { ppu?: { vramMem?: Uint8Array, spriteMem?: Uint8Array } }).ppu
  const v = ppu?.vramMem
  if (!v) return
  const data = imageData.data
  const setPx = (x: number, y: number, color: number) => {
    const offset = (y * 256 + x) * 4
    data[offset] = (color >> 16) & 0xff
    data[offset + 1] = (color >> 8) & 0xff
    data[offset + 2] = color & 0xff
    data[offset + 3] = 0xff
  }
  // JSNES renders Tetris gameplay background as black, so draw the
  // background and sprites directly from PPU memory instead.
  for (let y = 0; y < 240; y++) {
    for (let x = 0; x < 256; x++) {
      const tx = x >> 3
      const ty = y >> 3
      const tile = v[0x2000 + ty * 32 + tx]
      const attr = v[0x23c0 + (ty >> 2) * 8 + (tx >> 2)]
      const palSel = (attr >> (((ty & 2) << 1) | (tx & 2))) & 3
      const row = y & 7
      const lo = v[0x1000 + tile * 16 + row]
      const hi = v[0x1000 + tile * 16 + row + 8]
      const bit = 7 - (x & 7)
      const ci = ((hi >> bit) & 1) * 2 + ((lo >> bit) & 1)
      const col = ci === 0 ? v[0x3f00] : v[0x3f00 + palSel * 4 + ci]
      setPx(x, y, NES_PALETTE[col & 63])
    }
  }
  const oam = ppu?.spriteMem
  if (oam) {
    for (let s = 63; s >= 0; s--) {
      const sy = oam[s * 4] + 1
      const tile = oam[s * 4 + 1]
      const at = oam[s * 4 + 2]
      const sx = oam[s * 4 + 3]
      if (sy >= 240) continue
      const palSel = at & 3
      const flipX = at & 64
      const flipY = at & 128
      for (let r = 0; r < 8; r++) {
        for (let c = 0; c < 8; c++) {
          const rr = flipY ? 7 - r : r
          const cc = flipX ? 7 - c : c
          const lo = v[tile * 16 + rr]
          const hi = v[tile * 16 + rr + 8]
          const bit = 7 - cc
          const ci = ((hi >> bit) & 1) * 2 + ((lo >> bit) & 1)
          if (ci === 0) continue
          const x = sx + c
          const y = sy + r
          if (x < 256 && y < 240) setPx(x, y, NES_PALETTE[v[0x3f10 + palSel * 4 + ci] & 63])
        }
      }
    }
  }
  context.putImageData(imageData, 0, 0)
}

function press(button: number) {
  if (audio && audio.state !== 'running') void audio.resume()
  nes?.buttonDown(1, button as never)
}
function release(button: number) {
  nes?.buttonUp(1, button as never)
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
    if (frameCount === startPulseFrame && mode.value === 'armed') press(Controller.BUTTON_START)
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

async function loadRomBytes(data: ArrayBuffer) {
  const bytes = new Uint8Array(data)
  if (!isNesRom(bytes)) throw new Error('That file does not look like an NES ROM.')
  romBytes = bytes
  ensureNes().loadROM(bytes)
  romReady.value = true
  mode.value = 'ready'
  status.value = 'Game ready.'
}

function startSprint() {
  if (!romBytes) return
  enterFullscreen()
  const audioContext = ensureAudio()
  ensureNes(audioContext.sampleRate)
  if (!nes) return
  result.value = undefined
  lines.value = 0
  score.value = 0
  level.value = 0
  finalLines.value = 0
  finalScore.value = 0
  elapsed.value = 0
  endReason.value = ''
  sprintStartedAt = 0
  gameplayFrames = 0
  lastStartPulseAt = performance.now()
  saved = false
  mode.value = 'armed'
  status.value = 'Starting the game...'
  releaseAllButtons()
  nes.loadROM(romBytes)
  releaseAllButtons()
  startPulseFrame = frameCount + 55
  startReleaseFrame = frameCount + 75
}

function saveScore() {
  const encoded = finalLines.value * 1_000_000 + finalScore.value
  return run(async () => {
    result.value = await api<Award>('attempts', { slug: 'tetris', score: encoded })
    await loadHighScores()
  })
}

function endRun(reason: string) {
  if (mode.value === 'done' || saved) return
  releaseAllButtons()
  saved = true
  finalLines.value = lines.value
  finalScore.value = score.value
  endReason.value = reason
  mode.value = 'done'
  status.value = `${reason}. Saving your lines...`
  void saveScore()
}

function bcd(byte: number) {
  return (byte >> 4) * 10 + (byte & 0x0f)
}

function readState() {
  if (!nes) return
  const mem = (nes as unknown as { cpu?: { mem?: Uint8Array } }).cpu?.mem
  if (!mem) return
  lines.value = bcd(mem[0x0050]) + bcd(mem[0x0051]) * 100
  score.value = (bcd(mem[0x0053]) + bcd(mem[0x0054]) * 100 + bcd(mem[0x0055]) * 10000) * 10
  level.value = mem[0x0064]
  const gameState = mem[0x00c0]

  if (mode.value === 'armed') {
    const pieceActive = (mem[0x0060] | mem[0x0062] | mem[0x0065]) !== 0
    if (pieceActive) {
      gameplayFrames++
      if (gameplayFrames >= 10) {
        startPulseFrame = -1
        startReleaseFrame = -1
        release(Controller.BUTTON_START)
        sprintStartedAt = performance.now()
        elapsed.value = 0
        mode.value = 'playing'
        status.value = ''
      }
    } else if (performance.now() - lastStartPulseAt > 1200) {
      lastStartPulseAt = performance.now()
      startPulseFrame = frameCount + 5
      startReleaseFrame = frameCount + 25
    }
    return
  }
  if (mode.value !== 'playing') return
  elapsed.value = Math.min(sprintLength, (performance.now() - sprintStartedAt) / 1000)
  if (gameState === 5) endRun('Game over')
  else if (elapsed.value >= sprintLength) endRun('Time! Sprint over')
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

function decode(entry: TetrisHighScore) {
  return { lines: Math.floor(entry.score / 1_000_000), points: entry.score % 1_000_000 }
}

async function loadHighScores() {
  try { highScores.value = await api<typeof highScores.value>('tetris-high-scores') } catch { highScores.value = [] }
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
      const response = await fetch(`${import.meta.env.BASE_URL}tetris.nes`)
      if (!response.ok) throw new Error(`Could not load the game ROM (HTTP ${response.status}).`)
      await loadRomBytes(await response.arrayBuffer())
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
    <p class="eyebrow">Two-minute sprint</p>
    <h1>Tetris Lines</h1>
    <p>Clear as many lines as you can in two minutes. Score breaks ties.</p>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
    <p v-if="!romReady" role="status">{{ status }}</p>

    <Teleport to="body">
    <div ref="wrap" class="nes-wrap" :class="{ 'nes-wrap--fullscreen': fullscreen }" @touchstart.prevent @touchmove.prevent>
      <div v-if="mode === 'playing'" class="tetris-hud" aria-label="Sprint status">
        <span>{{ clock }}</span>
        <span>{{ lines }} lines</span>
        <span>{{ score.toLocaleString() }}</span>
      </div>

      <div class="nes-screen-area">
        <canvas ref="canvas" class="nes-screen" width="256" height="240" role="img" aria-label="Tetris emulator screen"></canvas>
      </div>

      <div v-if="romReady && mode !== 'done'" class="nes-deck" aria-label="NES touch controls">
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

      <div v-if="mode === 'done'" class="rooftop-modal" role="dialog" aria-modal="true" aria-labelledby="tetris-result-title" @touchstart.stop @touchmove.stop>
        <div class="rooftop-modal-panel stack">
          <h2 id="tetris-result-title">{{ endReason }}</h2>
          <p class="rooftop-final-score">{{ finalLines }} lines</p>
          <p>Score: {{ finalScore.toLocaleString() }}</p>
          <p v-if="result">{{ `Saved. +${result.added} party points.${result.unchanged ? ' Your best lines stand.' : ''}` }}</p>
          <div class="actions rooftop-modal-actions">
            <button type="button" :disabled="!canStart || busy" @pointerdown.prevent="startSprint"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Play again</button>
            <button class="secondary" type="button" @pointerdown.prevent="exitFullscreen">Done</button>
          </div>
        </div>
      </div>
    </div>
    </Teleport>

    <div v-if="romReady && mode !== 'done'" class="actions nes-start-actions">
      <button v-if="canStart" type="button" :disabled="busy" @click="startSprint"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Start sprint</button>
    </div>

    <section class="launch-high-scores">
      <h2>Tetris Lines high scores</h2>
      <p v-if="!highScores.length">No Tetris Lines high scores yet.</p>
      <ol v-else class="arcade-scores" role="list">
        <li v-for="(entry, index) in highScores.slice(0, 10)" :key="entry.name" :class="{ 'arcade-score--you': entry.isYou }"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ entry.name }} <span v-if="entry.isYou" class="arcade-you">You</span></strong><span class="arcade-score">{{ decode(entry).lines }} lines · {{ decode(entry).points.toLocaleString() }}</span></li>
      </ol>
    </section>
  </section>
</template>
