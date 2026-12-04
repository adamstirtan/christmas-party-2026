<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, ref } from 'vue'
import { Cookie as CookieIcon } from '@lucide/vue'
import { api, useAction, type Award } from './api'
import type { FaceLandmarker } from '@mediapipe/tasks-vision'

const version = '0.10.22-rc.20250304'
const seconds = ref(20)
const score = ref(0)
const result = ref<Award>()
const mode = ref<'idle' | 'loading' | 'camera' | 'done'>('idle')
const notice = ref('')
const video = ref<HTMLVideoElement>()
const cookie = ref({ x: 0.5, y: 0.5 })
const burst = ref<{ x: number; y: number; id: number }>()
const verdict = computed(() => score.value === 12 ? 'Cookie legend!' : score.value >= 7 ? 'The cookie jar never stood a chance.' : score.value > 0 ? 'Crumb-believable effort!' : 'The cookies got away!')
const { busy, error, run } = useAction()
let stream: MediaStream | undefined
let detector: FaceLandmarker | undefined
let frame = 0
let generation = 0
let started = 0
let spawned = 0
let lastVideoTime = -1
let faceSeen = 0
const ready = ref(false)
let edge = -1
let origin = { x: 0, y: 0 }
let target = { x: 0, y: 0 }
let flight = 0
let audio: AudioContext | undefined
let crunch: AudioBuffer | undefined
const radius = 0.085

function stop() {
  generation++
  cancelAnimationFrame(frame)
  stream?.getTracks().forEach(track => track.stop())
  stream = undefined
  detector?.close()
  detector = undefined
}

function spawn(now: number) {
  edge = edge < 0 ? Math.floor(Math.random() * 4) : (edge + 1 + Math.floor(Math.random() * 3)) % 4
  const lane = () => 0.28 + Math.random() * 0.44
  const near = 0.035
  const far = 1 - near
  origin = [{ x: near, y: lane() }, { x: lane(), y: near }, { x: far, y: lane() }, { x: lane(), y: far }][edge]
  target = [{ x: far, y: lane() }, { x: lane(), y: far }, { x: near, y: lane() }, { x: lane(), y: near }][edge]
  cookie.value = origin
  flight = 2550 + Math.random() * 850
  spawned = now
}

function audioUnavailable(error: unknown) { console.warn('Cookie crunch audio is unavailable.', error) }

function enableAudio() {
  try {
    audio ??= new AudioContext()
    if (!crunch) {
      crunch = audio.createBuffer(1, Math.ceil(audio.sampleRate * 0.19), audio.sampleRate)
      const samples = crunch.getChannelData(0)
      for (let i = 0; i < samples.length; i++) {
        const t = i / audio.sampleRate
        const envelope = Math.exp(-t * 29) + (t > 0.055 ? 0.45 * Math.exp(-(t - 0.055) * 48) : 0)
        samples[i] = (Math.random() * 2 - 1) * envelope * 0.32
      }
    }
    void audio.resume().catch(audioUnavailable)
  } catch (cause) { audioUnavailable(cause) }
}

function playCrunch() {
  if (!audio || !crunch || audio.state !== 'running') return
  const sound = audio.createBufferSource()
  const filter = audio.createBiquadFilter()
  filter.type = 'bandpass'
  filter.frequency.value = 1800
  filter.Q.value = 0.65
  sound.buffer = crunch
  sound.connect(filter).connect(audio.destination)
  sound.onended = () => { sound.disconnect(); filter.disconnect() }
  sound.start()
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
  burst.value = { ...cookie.value, id: score.value }
  playCrunch()
  if (score.value === 12) finish()
  else spawn(now)
}

function play() {
  ready.value = false
  started = faceSeen = performance.now()
  lastVideoTime = -1
  seconds.value = 20
  mode.value = 'camera'
  frame = requestAnimationFrame(tick)
}

function cameraFailed(reason: string) {
  if (mode.value === 'camera' && ready.value) {
    notice.value = `${reason} Your round ended.`
    finish()
    return
  }
  stop()
  notice.value = `${reason} Check camera permissions and lighting, then try again.`
  mode.value = 'idle'
}

function tick(now: number) {
  if (ready.value) seconds.value = Math.max(0, Math.ceil(20 - (now - started) / 1000))
  if (!seconds.value) { finish(); return }
  if (ready.value) {
    const progress = (now - spawned) / flight
    if (progress >= 1) spawn(now)
    else cookie.value = { x: origin.x + (target.x - origin.x) * progress, y: origin.y + (target.y - origin.y) * progress }
  }
  const element = video.value
  if (mode.value === 'camera' && detector && element && element.readyState >= 2 && lastVideoTime !== element.currentTime) {
    lastVideoTime = element.currentTime
    try {
      const points = detector.detectForVideo(element, now).faceLandmarks[0]
      const [upper, lower, left, right] = points ? [points[13], points[14], points[61], points[291]] : []
      if (upper && lower && left && right) {
        faceSeen = now
        if (!ready.value) { ready.value = true; started = now; spawn(now) }
        const width = element.videoWidth
        const height = element.videoHeight
        // Map landmarks into the centered square crop and mirrored preview.
        const side = Math.min(width, height)
        const x = 1 - (((upper.x + lower.x) / 2 * width - (width - side) / 2) / side)
        const y = ((upper.y + lower.y) / 2 * height - (height - side) / 2) / side
        const mouthRadius = Math.abs(left.x - right.x) * width / side / 2
        const gap = Math.abs(upper.y - lower.y) * height / side
        if (gap > mouthRadius * 0.35 && Math.hypot(x - cookie.value.x, y - cookie.value.y) <= radius + mouthRadius) catchCookie(now)
      }
    } catch { cameraFailed('Face detection stopped.'); return }
  }
  if (mode.value === 'camera' && now - faceSeen > 5000) { cameraFailed('No face was detected.'); return }
  if (mode.value === 'camera') frame = requestAnimationFrame(tick)
}

async function start() {
  stop()
  enableAudio()
  const attempt = generation
  score.value = 0
  result.value = undefined
  error.value = ''
  notice.value = ''
  burst.value = undefined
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
    if (attempt === generation) play()
  } catch { if (attempt === generation) cameraFailed('Camera or face tracking is unavailable.') }
}

onBeforeUnmount(() => {
  stop()
  if (audio) void audio.close().catch(audioUnavailable)
})
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Station · Camera challenge</p><h1>Olivia’s Cookie Crunch</h1>
    <p>Line up with the cookie and open your mouth to catch it. Camera video stays on your device.</p>
    <p v-if="notice" role="status">{{ notice }}</p>
    <div v-if="mode === 'loading' || mode === 'camera' || (mode === 'done' && burst)" class="arena cookie-arena" :style="{ '--cookie-size': `${radius * 200}%` }">
      <video ref="video" muted autoplay playsinline></video>
      <CookieIcon v-if="mode === 'camera' && ready" aria-hidden="true" class="cookie" :stroke-width="2.5" :style="{ left: `${cookie.x * 100}%`, top: `${cookie.y * 100}%` }" />
      <div v-if="burst" :key="burst.id" class="cookie-burst" aria-hidden="true" :style="{ left: `${burst.x * 100}%`, top: `${burst.y * 100}%` }" @animationend.self="burst = undefined">
        <span>CRUNCH!</span>
        <i v-for="crumb in 8" :key="crumb" :style="{ '--angle': `${crumb * 45}deg` }"></i>
      </div>
    </div>
    <p v-if="mode === 'loading'" role="status">Starting camera and face tracking…</p>
    <p v-if="mode === 'camera' && !ready" role="status">Center your face in the preview to begin.</p>
    <p v-if="mode === 'camera' && ready">{{ seconds }} seconds · {{ score }}/12 cookies</p>
    <div v-if="mode === 'done'" class="cookie-result stack" role="status">
      <h2>{{ verdict }}</h2>
      <p><strong>{{ score }}/12</strong> cookies caught</p>
      <p v-if="busy">Saving your score…</p>
      <p v-else-if="result">{{ result.unchanged ? `Personal best: ${result.score}/12.` : `+${result.added} points!` }}</p>
    </div>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
    <button v-if="mode === 'idle' || mode === 'done'" :disabled="busy" @click="start">{{ mode === 'done' ? 'Play again' : 'Start game' }}</button>
    <button v-if="mode === 'done' && error" class="secondary" :disabled="busy" @click="save">Retry saving score</button>
  </section>
</template>
