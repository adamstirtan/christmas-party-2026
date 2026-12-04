<script setup lang="ts">
import { onBeforeUnmount, ref } from 'vue'
import { api, useAction, type Award } from './api'

const mode = ref<'idle' | 'motion' | 'hold' | 'done'>('idle')
const fill = ref(0)
const seconds = ref(12)
const instruction = ref('')
const result = ref<Award>()
const { busy, error, run } = useAction()
const Motion = window.DeviceOrientationEvent as (typeof DeviceOrientationEvent & { requestPermission?: () => Promise<string> }) | undefined
let frame = 0
let last = 0
let started = 0
let beta = 0
let sensorAt = 0
let spillUntil = 0
let holding = false
let generation = 0

function tilt(event: DeviceOrientationEvent) {
  if (event.beta !== null) { beta = Math.abs(event.beta); sensorAt = performance.now() }
}

function shake(event: DeviceMotionEvent) {
  const { x, y, z } = event.acceleration ?? {}
  if (Math.hypot(x ?? 0, y ?? 0, z ?? 0) > 14) spillUntil = performance.now() + 400
}

function stop() {
  generation++
  cancelAnimationFrame(frame)
  window.removeEventListener('deviceorientation', tilt)
  window.removeEventListener('devicemotion', shake)
  holding = false
}

function save() {
  return run(async () => { result.value = await api<Award>('attempts', { slug: 'eggnog', score: Math.floor(fill.value) }) })
}

function tick(now: number) {
  const step = Math.min(now - last, 100) / 1000
  last = now
  if (mode.value === 'motion' && now - (sensorAt || started) > 2000) { void start(false, 'Motion is unavailable. '); return }
  if (mode.value === 'hold') {
    if (holding) fill.value = Math.min(100, fill.value + step * 15)
  } else if (sensorAt && (beta > 125 || now < spillUntil)) {
    instruction.value = 'Spill! Ease back and keep steady.'
    fill.value = Math.max(0, fill.value - step * 25)
  } else if (sensorAt && beta >= 75 && beta <= 115) {
    instruction.value = 'Perfect tilt. Hold it there!'
    fill.value = Math.min(100, fill.value + step * 23)
  } else instruction.value = 'Tilt the top of your phone back until you reach the sweet spot.'
  seconds.value = Math.max(0, Math.ceil(12 - (now - started) / 1000))
  if (seconds.value > 0 && fill.value < 100) { frame = requestAnimationFrame(tick); return }
  stop()
  mode.value = 'done'
  if (fill.value >= 1) void save()
}

async function start(motion: boolean, note = '') {
  stop()
  const attempt = generation
  if (motion) {
    try {
      if (!Motion || Motion.requestPermission && await Motion.requestPermission() !== 'granted') { motion = false; note = 'Motion is unavailable. ' }
    } catch { motion = false; note = 'Motion permission was not granted. ' }
  }
  if (generation !== attempt) return
  if (motion) {
    window.addEventListener('deviceorientation', tilt)
    window.addEventListener('devicemotion', shake)
  }
  beta = sensorAt = spillUntil = fill.value = 0
  seconds.value = 12
  result.value = undefined
  error.value = ''
  instruction.value = motion ? 'Waiting for motion…' : note + 'Press and hold to fill the glass.'
  mode.value = motion ? 'motion' : 'hold'
  started = last = performance.now()
  frame = requestAnimationFrame(tick)
}

function press(event: PointerEvent) {
  if (event.button !== 0) return
  if (event.currentTarget instanceof HTMLElement) event.currentTarget.setPointerCapture(event.pointerId)
  holding = true
}

onBeforeUnmount(stop)
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Station · Motion challenge</p><h1>Virtual Eggnog Chug</h1>
    <p>Fill the glass in 12 seconds. Tilt steadily to avoid spilling, or play with the hold button.</p>
    <progress :value="fill" max="100" aria-label="Eggnog glass"></progress>
    <p>{{ Math.floor(fill) }}% full <template v-if="mode === 'motion' || mode === 'hold'">· {{ seconds }} seconds</template></p>
    <p v-if="mode === 'motion' || mode === 'hold'" role="status">{{ instruction }}</p>
    <button v-if="mode === 'hold'" class="hold" @pointerdown="press" @pointerup="holding = false" @pointercancel="holding = false" @lostpointercapture="holding = false"
      @keydown.space.prevent="holding = true" @keyup.space.prevent="holding = false" @keydown.enter.prevent="holding = true" @keyup.enter.prevent="holding = false" @blur="holding = false">Hold to pour</button>
    <p v-if="mode === 'done' && result" role="status">{{ result.unchanged ? `Best: ${result.score}%.` : `+${result.added} points.` }}</p>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
    <div class="actions">
      <button v-if="mode === 'idle' || mode === 'done'" :disabled="busy" @click="start(true)">Play with motion</button>
      <button v-if="mode !== 'hold'" class="secondary" :disabled="busy" @click="start(false)">Play by holding</button>
      <button v-if="mode === 'done' && error" :disabled="busy" @click="save">Retry saving score</button>
    </div>
  </section>
</template>
