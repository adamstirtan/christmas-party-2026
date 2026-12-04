<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, ref } from 'vue'
import { Bomb, Cookie as CookieIcon, Heart, Play, RotateCcw } from '@lucide/vue'
import { api, useAction, type Award, type CookieHighScore } from './api'
import type { FaceLandmarker } from '@mediapipe/tasks-vision'

interface Item {
  id: number
  type: 'cookie' | 'bomb'
  x: number
  y: number
  vx: number
  vy: number
  radius: number
  rotation: number
  spin: number
}

const version = '0.10.22-rc.20250304'
const score = ref(0)
const lives = ref(3)
const result = ref<Award>()
const highScores = ref<CookieHighScore[]>([])
const mode = ref<'idle' | 'loading' | 'camera' | 'done'>('idle')
const notice = ref('')
const video = ref<HTMLVideoElement>()
const items = ref<Item[]>([])
const burst = ref<{ x: number; y: number; id: number; text: string; bomb?: boolean }>()
const verdict = computed(() => score.value >= 30 ? 'Cookie legend!' : score.value >= 18 ? 'The cookie jar never stood a chance.' : score.value > 0 ? 'Crumb-believable effort!' : 'The cookies got away!')
const { busy, error, run } = useAction()
let stream: MediaStream | undefined
let detector: FaceLandmarker | undefined
let frame = 0
let generation = 0
let last = 0
let lastVideoTime = -1
let faceSeen = 0
let nextSpawn = 0
let nextId = 1
let burstId = 1
const ready = ref(false)
let mouth = { x: 0.5, y: 0.5, radius: 0.08, open: false }
let audio: AudioContext | undefined
let crunch: AudioBuffer | undefined
const gravity = 1.18

function stop() {
  generation++
  cancelAnimationFrame(frame)
  stream?.getTracks().forEach(track => track.stop())
  stream = undefined
  detector?.close()
  detector = undefined
}

async function loadHighScores() {
  try { highScores.value = await api<CookieHighScore[]>('cookie-high-scores') } catch { highScores.value = [] }
}

function save() {
  return run(async () => { result.value = await api<Award>('attempts', { slug: 'cookie', score: score.value }); await loadHighScores() })
}

function finish() {
  stop()
  mode.value = 'done'
  if (score.value > 0) void save()
}

function loseLife(text: string, x: number, y: number, bomb = false) {
  lives.value--
  burst.value = { x, y, id: burstId++, text, bomb }
  notice.value = lives.value > 0 ? `${text} ${lives.value} ${lives.value === 1 ? 'life' : 'lives'} left.` : `${text} Game over.`
  if (bomb) playBoom()
  else playMiss()
  if (lives.value <= 0) finish()
}

function spawn(now: number) {
  const bombChance = Math.min(0.34, 0.2 + score.value * 0.006)
  const count = score.value >= 14 && Math.random() < 0.28 ? 2 : 1
  for (let i = 0; i < count; i++) {
    const x = 0.16 + Math.random() * 0.68
    const apex = 0.12 + Math.random() * 0.18
    const startY = 1.08
    items.value.push({
      id: nextId++,
      type: Math.random() < bombChance ? 'bomb' : 'cookie',
      x,
      y: startY,
      vx: (0.5 - x) * (0.08 + Math.random() * 0.16),
      vy: -Math.sqrt(2 * gravity * (startY - apex)),
      radius: 0.075 + Math.random() * 0.018,
      rotation: Math.random() * 360,
      spin: (Math.random() - 0.5) * 180,
    })
  }
  nextSpawn = now + Math.max(520, 980 - score.value * 18) + Math.random() * 180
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

function playBoom() {
  if (!audio || audio.state !== 'running') return
  const now = audio.currentTime
  const oscillator = audio.createOscillator()
  const gain = audio.createGain()
  oscillator.type = 'sine'
  oscillator.frequency.setValueAtTime(140, now)
  oscillator.frequency.exponentialRampToValueAtTime(38, now + 0.28)
  gain.gain.setValueAtTime(0.22, now)
  gain.gain.exponentialRampToValueAtTime(0.001, now + 0.3)
  oscillator.connect(gain).connect(audio.destination)
  oscillator.start(now)
  oscillator.stop(now + 0.3)
}

function playMiss() {
  if (!audio || audio.state !== 'running') return
  const now = audio.currentTime
  const oscillator = audio.createOscillator()
  const gain = audio.createGain()
  oscillator.type = 'triangle'
  oscillator.frequency.setValueAtTime(420, now)
  oscillator.frequency.exponentialRampToValueAtTime(180, now + 0.16)
  gain.gain.setValueAtTime(0.08, now)
  gain.gain.exponentialRampToValueAtTime(0.001, now + 0.18)
  oscillator.connect(gain).connect(audio.destination)
  oscillator.start(now)
  oscillator.stop(now + 0.18)
}

function eat(item: Item) {
  items.value = items.value.filter(entry => entry.id !== item.id)
  if (item.type === 'bomb') {
    loseLife('BOOM!', item.x, item.y, true)
    return
  }
  score.value++
  burst.value = { x: item.x, y: item.y, id: burstId++, text: 'CRUNCH!' }
  playCrunch()
}

function play() {
  ready.value = false
  faceSeen = last = performance.now()
  lastVideoTime = -1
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
  const dt = Math.min(0.04, (now - last) / 1000 || 0)
  last = now
  if (ready.value) {
    if (now >= nextSpawn) spawn(now)
    const remaining: Item[] = []
    for (const item of items.value) {
      item.vy += gravity * dt
      item.x += item.vx * dt
      item.y += item.vy * dt
      item.rotation += item.spin * dt
      if (mouth.open && Math.hypot(mouth.x - item.x, mouth.y - item.y) <= item.radius + mouth.radius * 0.8) {
        eat(item)
        if (mode.value !== 'camera') return
        continue
      }
      if (item.y > 1.14 && item.vy > 0) {
        if (item.type === 'cookie') {
          loseLife('MISS!', Math.min(0.92, Math.max(0.08, item.x)), 0.92)
          if (mode.value !== 'camera') return
        }
        continue
      }
      remaining.push(item)
    }
    items.value = remaining
  }
  const element = video.value
  if (mode.value === 'camera' && detector && element && element.readyState >= 2 && lastVideoTime !== element.currentTime) {
    lastVideoTime = element.currentTime
    try {
      const points = detector.detectForVideo(element, now).faceLandmarks[0]
      const [upper, lower, left, right] = points ? [points[13], points[14], points[61], points[291]] : []
      if (upper && lower && left && right) {
        faceSeen = now
        if (!ready.value) { ready.value = true; nextSpawn = now + 250 }
        const width = element.videoWidth
        const height = element.videoHeight
        const side = Math.min(width, height)
        const x = 1 - (((upper.x + lower.x) / 2 * width - (width - side) / 2) / side)
        const y = ((upper.y + lower.y) / 2 * height - (height - side) / 2) / side
        const mouthRadius = Math.abs(left.x - right.x) * width / side / 2
        const gap = Math.abs(upper.y - lower.y) * height / side
        mouth = { x, y, radius: mouthRadius, open: gap > mouthRadius * 0.35 }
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
  lives.value = 3
  items.value = []
  result.value = undefined
  error.value = ''
  notice.value = ''
  burst.value = undefined
  nextId = 1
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

void loadHighScores()

onBeforeUnmount(() => {
  stop()
  if (audio) void audio.close().catch(audioUnavailable)
})
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Station · Camera challenge</p><h1>Olivia’s Cookie Crunch</h1>
    <p>Cookies and bombs launch from the bottom. Eat the cookies, dodge the bombs, and do not let a cookie fall. You have 3 lives. Camera video stays on your device.</p>
    <p v-if="notice" role="status">{{ notice }}</p>
    <div v-if="mode === 'loading' || mode === 'camera' || (mode === 'done' && burst)" class="arena cookie-arena">
      <video ref="video" muted autoplay playsinline></video>
      <template v-if="mode === 'camera' && ready">
        <CookieIcon v-for="item in items.filter(entry => entry.type === 'cookie')" :key="item.id" aria-hidden="true" class="cookie" :stroke-width="2.5" :style="{ left: `${item.x * 100}%`, top: `${item.y * 100}%`, width: `${item.radius * 200}%`, height: `${item.radius * 200}%`, transform: `translate(-50%, -50%) rotate(${item.rotation}deg)` }" />
        <Bomb v-for="item in items.filter(entry => entry.type === 'bomb')" :key="item.id" aria-hidden="true" class="bomb" :stroke-width="2.5" :style="{ left: `${item.x * 100}%`, top: `${item.y * 100}%`, width: `${item.radius * 200}%`, height: `${item.radius * 200}%`, transform: `translate(-50%, -50%) rotate(${item.rotation}deg)` }" />
      </template>
      <div v-if="burst" :key="burst.id" class="cookie-burst" :class="{ bomb: burst.bomb }" aria-hidden="true" :style="{ left: `${burst.x * 100}%`, top: `${burst.y * 100}%` }" @animationend.self="burst = undefined">
        <span>{{ burst.text }}</span>
        <i v-for="crumb in 8" :key="crumb" :style="{ '--angle': `${crumb * 45}deg` }"></i>
      </div>
    </div>
    <p v-if="mode === 'loading'" role="status">Starting camera and face tracking…</p>
    <p v-if="mode === 'camera' && !ready" role="status">Center your face in the preview to begin.</p>
    <p v-if="mode === 'camera' && ready">Score {{ score }} · Lives <span class="lives"><Heart v-for="n in lives" :key="n" aria-hidden="true" :size="16" :stroke-width="2" /></span></p>
    <div v-if="mode === 'done'" class="cookie-result stack" role="status">
      <h2>{{ verdict }}</h2>
      <p><strong>{{ score }}</strong> cookies caught</p>
      <p v-if="busy">Saving your score…</p>
      <p v-else-if="result">{{ `+${result.added} points! ${result.unchanged ? 'Personal best' : 'New personal best'}: ${result.score} cookies.` }}</p>
    </div>
    <section class="cookie-high-scores" aria-label="Cookie Crunch high scores">
      <h2>High scores</h2>
      <ol v-if="highScores.length" class="arcade-scores">
        <li v-for="(entry, index) in highScores.slice(0, 10)" :key="`${entry.name}-${entry.score}`"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ entry.name }}</strong><span class="arcade-score">{{ entry.score }}</span></li>
      </ol>
      <p v-else>No high scores yet.</p>
    </section>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
    <button v-if="mode === 'idle' || mode === 'done'" :disabled="busy" @click="start"><Play aria-hidden="true" :size="20" :stroke-width="2" /> {{ mode === 'done' ? 'Play again' : 'Start game' }}</button>
    <button v-if="mode === 'done' && error" class="secondary" :disabled="busy" @click="save"><RotateCcw aria-hidden="true" :size="20" :stroke-width="2" /> Retry saving score</button>
  </section>
</template>
