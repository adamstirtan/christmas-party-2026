<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref } from 'vue'
import { api, useAction, type Award } from './api'
import type { FaceLandmarker } from '@mediapipe/tasks-vision'

const version = '0.10.22-rc.20250304'
const seconds = ref(20)
const score = ref(0)
const result = ref<Award>()
const mode = ref<'idle' | 'loading' | 'camera' | 'tap' | 'done'>('idle')
const notice = ref('')
const video = ref<HTMLVideoElement>()
const cookie = ref({ x: 0.5, y: 0.5 })
const marker = ref<{ x: number; y: number }>()
const { busy, error, run } = useAction()
let stream: MediaStream | undefined
let detector: FaceLandmarker | undefined
let frame = 0
let generation = 0
let started = 0
let spawned = 0
let lastVideoTime = -1
let faceSeen = 0
let ready = false
const radius = 0.055

function stop() {
  generation++
  cancelAnimationFrame(frame)
  stream?.getTracks().forEach(track => track.stop())
  stream = undefined
  detector?.close()
  detector = undefined
  marker.value = undefined
}

function spawn(now: number) {
  cookie.value = { x: 0.07 + Math.random() * 0.08, y: 0.24 + Math.random() * 0.54 }
  spawned = now
}

function finish() {
  stop()
  mode.value = 'done'
  if (score.value > 0) void save()
}

function save() {
  return run(async () => { result.value = await api<Award>('attempts', { slug: 'cookie', score: score.value }) })
}

function catchCookie(now: number) {
  score.value++
  if (score.value === 12) finish()
  else spawn(now)
}

function tap() { if (mode.value === 'tap') catchCookie(performance.now()) }

function play(useCamera: boolean) {
  ready = !useCamera
  started = faceSeen = performance.now()
  lastVideoTime = -1
  seconds.value = 20
  spawn(started)
  mode.value = useCamera ? 'camera' : 'tap'
  frame = requestAnimationFrame(tick)
}

function fallback(reason: string) {
  stop()
  notice.value = reason + ' Tap the cookies instead.'
  play(false)
}

function tick(now: number) {
  if (ready) seconds.value = Math.max(0, Math.ceil(20 - (now - started) / 1000))
  if (!seconds.value) { finish(); return }
  if (ready) {
    const elapsed = (now - spawned) / 1000
    if (elapsed > 3.5) spawn(now)
    else cookie.value = { x: 0.09 + elapsed * 0.23, y: cookie.value.y }
  }
  const element = video.value
  if (mode.value === 'camera' && detector && element && element.readyState >= 2 && lastVideoTime !== element.currentTime) {
    lastVideoTime = element.currentTime
    try {
      const points = detector.detectForVideo(element, now).faceLandmarks[0]
      const [upper, lower, left, right] = points ? [points[13], points[14], points[61], points[291]] : []
      if (upper && lower && left && right) {
        faceSeen = now
        if (!ready) { ready = true; started = now; spawn(now) }
        const width = element.videoWidth
        const height = element.videoHeight
        // Map landmarks into the centered square crop and mirrored preview.
        const side = Math.min(width, height)
        const x = 1 - (((upper.x + lower.x) / 2 * width - (width - side) / 2) / side)
        const y = ((upper.y + lower.y) / 2 * height - (height - side) / 2) / side
        marker.value = { x, y }
        const mouthRadius = Math.abs(left.x - right.x) * width / side / 2
        const gap = Math.abs(upper.y - lower.y) * height / side
        if (gap > mouthRadius * 0.35 && Math.hypot(x - cookie.value.x, y - cookie.value.y) <= radius + mouthRadius) catchCookie(now)
      } else marker.value = undefined
    } catch { fallback('Face detection stopped.'); return }
  }
  if (mode.value === 'camera' && now - faceSeen > 5000) { fallback('No face was detected.'); return }
  if (mode.value === 'camera' || mode.value === 'tap') frame = requestAnimationFrame(tick)
}

async function start(useCamera: boolean) {
  stop()
  const attempt = generation
  score.value = 0
  result.value = undefined
  error.value = ''
  notice.value = ''
  if (!useCamera) { play(false); return }
  mode.value = 'loading'
  try {
    if (!navigator.mediaDevices?.getUserMedia) throw new Error('Camera unavailable')
    const feed = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'user', width: { ideal: 640 }, height: { ideal: 480 } }, audio: false })
    if (attempt !== generation) { feed.getTracks().forEach(track => track.stop()); return }
    stream = feed
    const { FaceLandmarker, FilesetResolver } = await import('@mediapipe/tasks-vision')
    const assets = await FilesetResolver.forVisionTasks(`https://cdn.jsdelivr.net/npm/@mediapipe/tasks-vision@${version}/wasm`)
    if (attempt !== generation) return
    const model = await FaceLandmarker.createFromOptions(assets, {
      baseOptions: { modelAssetPath: 'https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/1/face_landmarker.task' },
      runningMode: 'VIDEO', numFaces: 1,
    })
    if (attempt !== generation) { model.close(); return }
    detector = model
    await nextTick()
    if (!video.value) throw new Error('Camera preview unavailable')
    video.value.srcObject = feed
    await video.value.play()
    if (attempt === generation) play(true)
  } catch { if (attempt === generation) fallback('Camera or face tracking is unavailable.') }
}

onBeforeUnmount(stop)
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Station · Camera challenge</p><h1>Cookie Mouth Game</h1>
    <p>Line up with the cookie and open your mouth to catch it. Camera video stays on your device.</p>
    <p v-if="notice" role="status">{{ notice }}</p>
    <div v-if="mode === 'loading' || mode === 'camera' || mode === 'tap'" class="arena">
      <video v-if="mode !== 'tap'" ref="video" muted autoplay playsinline></video>
      <button v-if="mode === 'tap'" class="cookie" :style="{ left: `${cookie.x * 100}%`, top: `${cookie.y * 100}%` }" aria-label="Catch cookie" @click="tap">🍪</button>
      <span v-if="mode === 'camera'" aria-hidden="true" class="cookie" :style="{ left: `${cookie.x * 100}%`, top: `${cookie.y * 100}%` }">🍪</span>
      <span v-if="marker" class="mouth" aria-hidden="true" :style="{ left: `${marker.x * 100}%`, top: `${marker.y * 100}%` }"></span>
    </div>
    <p v-if="mode === 'loading'" role="status">Starting camera and face tracking…</p>
    <p v-if="mode === 'camera' || mode === 'tap'">{{ seconds }} seconds · {{ score }}/12 cookies</p>
    <p v-if="mode === 'done'" role="status">Caught {{ score }}/12 cookies. <span v-if="result">{{ result.unchanged ? `Best: ${result.score}/12.` : `+${result.added} points.` }}</span></p>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
    <div class="actions">
      <button v-if="mode === 'idle' || mode === 'done'" :disabled="busy" @click="start(true)">Play with camera</button>
      <button v-if="mode !== 'tap'" class="secondary" :disabled="busy" @click="start(false)">Play by tapping</button>
      <button v-if="mode === 'done' && error" :disabled="busy" @click="save">Retry saving score</button>
    </div>
  </section>
</template>
