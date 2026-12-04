<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import { ArrowRight, Crosshair, Play, Rocket, RotateCcw } from '@lucide/vue'
import { api, useAction, type Award, type LaunchHighScore } from './api'

type Phase = 'idle' | 'angle' | 'power' | 'flying' | 'between' | 'done'
type BoostType = 'trampoline' | 'balloon' | 'explosive' | 'chimney' | 'snowbank'

interface Boost {
  id: number
  x: number
  type: BoostType
  used: boolean
}

interface Particle {
  id: number
  x: number
  y: number
  vx: number
  vy: number
  life: number
  color: string
}

const phase = ref<Phase>('idle')
const angle = ref(38)
const power = ref(65)
const launches = ref(0)
const bestDistance = ref(0)
const distance = ref(0)
const message = ref('Tap to lock the angle, tap again to lock power.')
const result = ref<Award>()
const shots = ref<number[]>([])
const highScores = ref<LaunchHighScore[]>([])
const { busy, error, run } = useAction()

const groundY = 360
const present = ref({ x: 120, y: groundY - 18, vx: 0, vy: 0, rotation: 0 })
const boosts = ref<Boost[]>([])
const particles = ref<Particle[]>([])
let frame = 0
let last = 0
let oscillator = 0
let swingAt = 0
let particleId = 1
let audio: AudioContext | undefined

const camera = computed(() => Math.max(0, present.value.x - 240))
const verdict = computed(() => bestDistance.value >= 600 ? 'North Pole orbit!' : bestDistance.value >= 420 ? 'Epic bounce!' : bestDistance.value >= 260 ? 'Strong delivery.' : bestDistance.value > 0 ? 'The snowbank sends its regards.' : 'Ready for launch.')
const visibleBoosts = computed(() => boosts.value.filter((boost) => boost.x > camera.value - 120 && boost.x < camera.value + 920))
const canePath = computed(() => phase.value === 'flying' ? 'M58 -78 L92 -50 C104 -40 116 -50 110 -64' : 'M58 -78 L84 -104 C94 -116 108 -108 102 -94')
const markers = computed(() => {
  const start = Math.floor(camera.value / 600) * 600
  return Array.from({ length: 5 }, (_, index) => start + index * 600)
})

function stop() {
  cancelAnimationFrame(frame)
}

function sound(kind: 'launch' | 'bounce' | 'trampoline' | 'balloon' | 'explosive' | 'chimney' | 'snowbank' | 'stop') {
  try {
    audio ??= new AudioContext()
    if (audio.state === 'suspended') void audio.resume()
    const now = audio.currentTime
    const tone = (from: number, to: number, duration: number, type: OscillatorType, gainValue: number, delay = 0) => {
      const osc = audio!.createOscillator()
      const gain = audio!.createGain()
      osc.type = type
      osc.frequency.setValueAtTime(from, now + delay)
      osc.frequency.exponentialRampToValueAtTime(Math.max(30, to), now + delay + duration)
      gain.gain.setValueAtTime(gainValue, now + delay)
      gain.gain.exponentialRampToValueAtTime(0.001, now + delay + duration)
      osc.connect(gain).connect(audio!.destination)
      osc.start(now + delay)
      osc.stop(now + delay + duration)
    }
    const noise = (duration: number, gainValue: number, delay = 0) => {
      const buffer = audio!.createBuffer(1, Math.max(1, Math.floor(audio!.sampleRate * duration)), audio!.sampleRate)
      const data = buffer.getChannelData(0)
      for (let i = 0; i < data.length; i++) data[i] = (Math.random() * 2 - 1) * (1 - i / data.length)
      const source = audio!.createBufferSource()
      const gain = audio!.createGain()
      source.buffer = buffer
      gain.gain.setValueAtTime(gainValue, now + delay)
      gain.gain.exponentialRampToValueAtTime(0.001, now + delay + duration)
      source.connect(gain).connect(audio!.destination)
      source.start(now + delay)
    }
    if (kind === 'launch') { noise(.28, .16); tone(240, 880, .32, 'sawtooth', .08); tone(120, 55, .18, 'sine', .18) }
    else if (kind === 'bounce') tone(150, 65, .12, 'sine', .14)
    else if (kind === 'trampoline') tone(180, 620, .22, 'sine', .16)
    else if (kind === 'balloon') { tone(520, 980, .18, 'triangle', .14); noise(.06, .06) }
    else if (kind === 'explosive') { noise(.35, .28); tone(110, 38, .35, 'sine', .24) }
    else if (kind === 'chimney') { tone(220, 120, .12, 'square', .1); tone(330, 180, .1, 'square', .06, .05) }
    else if (kind === 'snowbank') noise(.16, .08)
    else { tone(180, 70, .18, 'sine', .16); tone(523, 523, .12, 'triangle', .1, .08); tone(784, 784, .16, 'triangle', .1, .2) }
  } catch { /* Sound is optional. */ }
}

async function loadHighScores() {
  try { highScores.value = await api<LaunchHighScore[]>('launch-high-scores') } catch { highScores.value = [] }
}

function save() {
  return run(async () => { result.value = await api<Award>('attempts', { slug: 'launch', score: Math.max(1, bestDistance.value) }); await loadHighScores() })
}

function makeBoosts() {
  const types: BoostType[] = ['trampoline', 'balloon', 'explosive', 'chimney', 'snowbank', 'trampoline', 'explosive', 'balloon']
  boosts.value = Array.from({ length: 90 }, (_, index) => ({
    id: index,
    x: 620 + index * 260 + Math.random() * 130,
    type: types[Math.floor(Math.random() * types.length)],
    used: false,
  }))
}

function resetPresent() {
  present.value = { x: 120, y: groundY - 18, vx: 0, vy: 0, rotation: 0 }
  distance.value = 0
  particles.value = []
  makeBoosts()
}

function burst(x: number, y: number, color: string, count = 18) {
  for (let i = 0; i < count; i++) {
    const angle = Math.random() * Math.PI * 2
    const speed = 70 + Math.random() * 220
    particles.value.push({ id: particleId++, x, y, vx: Math.cos(angle) * speed, vy: Math.sin(angle) * speed - 80, life: 0.7 + Math.random() * 0.5, color })
  }
}

function finishLaunch() {
  sound('stop')
  const shotDistance = Math.round(distance.value)
  shots.value.push(shotDistance)
  bestDistance.value = Math.max(bestDistance.value, shotDistance)
  if (launches.value >= 3) {
    phase.value = 'done'
    stop()
    if (bestDistance.value > 0) void save()
  } else {
    phase.value = 'between'
    message.value = `Launch ${launches.value} landed at ${Math.round(distance.value)}m. Best: ${bestDistance.value}m.`
  }
}

function applyBoost(boost: Boost) {
  sound(boost.type)
  boost.used = true
  const p = present.value
  if (boost.type === 'trampoline') {
    p.vy = -Math.max(430, Math.abs(p.vy) * 0.95)
    p.vx *= 1.08
    message.value = 'Trampoline bounce!'
    burst(p.x, groundY - 10, '#8ce8c3', 12)
  } else if (boost.type === 'balloon') {
    p.vy = -360
    p.vx *= 1.12
    message.value = 'Balloon lift!'
    burst(p.x, p.y, '#ff8fab', 16)
  } else if (boost.type === 'explosive') {
    p.vy = -620
    p.vx *= 1.38
    message.value = 'Explosive gift boost!'
    burst(p.x, groundY - 18, '#ffd681', 30)
  } else if (boost.type === 'chimney') {
    p.vy = -470
    p.vx *= 1.04
    message.value = 'Chimney bounce!'
    burst(p.x, groundY - 42, '#e8f6ff', 14)
  } else {
    p.vy = -150
    p.vx *= 0.52
    message.value = 'Snowbank drag.'
    burst(p.x, groundY - 6, '#ffffff', 10)
  }
}

function tick(now: number) {
  const dt = Math.min(0.033, (now - last) / 1000 || 0)
  last = now
  oscillator += dt

  if (phase.value === 'angle') angle.value = 38 + Math.sin(oscillator * 2.4) * 24
  if (phase.value === 'power') power.value = 67 + Math.sin(oscillator * 3.4) * 32

  if (phase.value === 'flying') {
    const p = present.value
    p.vy += 540 * dt
    p.x += p.vx * dt
    p.y += p.vy * dt
    p.rotation += p.vx * dt * 0.45
    distance.value = Math.max(0, (p.x - 120) / 12)

    let boosted = false
    for (const boost of boosts.value) {
      if (boost.used) continue
      const boostY = boost.type === 'balloon' ? groundY - 105 : groundY - 18
      if (Math.abs(p.x - boost.x) < 38 && Math.abs(p.y - boostY) < 42 && p.vy > -80) { applyBoost(boost); boosted = true }
    }

    if (!boosted && p.y >= groundY - 18 && p.vy >= 0) {
      p.y = groundY - 18
      if (p.vy > 150) {
        sound('bounce')
        p.vy = -p.vy * 0.42
        p.vx *= 0.82
        burst(p.x, groundY - 4, '#ffffff', 5)
      } else {
        p.vy = 0
        p.vx = Math.max(0, p.vx - 130 * dt)
        distance.value = Math.max(0, (p.x - 120) / 12)
        if (p.vx <= 6) {
          finishLaunch()
          return
        }
      }
    }
  }

  particles.value = particles.value
    .map((particle) => ({ ...particle, x: particle.x + particle.vx * dt, y: particle.y + particle.vy * dt, vy: particle.vy + 260 * dt, life: particle.life - dt }))
    .filter((particle) => particle.life > 0)

  if (phase.value !== 'done') frame = requestAnimationFrame(tick)
}

function startGame() {
  stop()
  launches.value = 0
  shots.value = []
  bestDistance.value = 0
  result.value = undefined
  error.value = ''
  resetPresent()
  phase.value = 'angle'
  oscillator = 0
  message.value = 'Tap to lock the angle.'
  last = performance.now()
  frame = requestAnimationFrame(tick)
}

function nextLaunch() {
  resetPresent()
  phase.value = 'angle'
  oscillator = 0
  message.value = 'Tap to lock the angle.'
  last = performance.now()
  frame = requestAnimationFrame(tick)
}

function action() {
  if (phase.value === 'angle') {
    phase.value = 'power'
    oscillator = 0
    message.value = 'Tap to lock power.'
    return
  }
  if (phase.value === 'power') {
    const radians = (angle.value * Math.PI) / 180
    const speed = 260 + power.value * 6.2
    present.value.vx = Math.cos(radians) * speed
    present.value.vy = -Math.sin(radians) * speed
    launches.value++
    sound('launch')
    swingAt = performance.now()
    phase.value = 'flying'
    message.value = 'Away it goes!'
    burst(present.value.x, present.value.y, '#ffd681', 10)
  }
}

void loadHighScores()
onBeforeUnmount(stop)
</script>

<template>
  <section class="card stack launch-page">
    <p class="eyebrow">Station · Launch challenge</p>
    <h1>Adam’s Present Launch</h1>
    <p>Lock the angle, lock the power, then hope the present finds a trampoline, balloon, chimney, or explosive gift. Playing earns 2 points, and your best distance goes on the launch high-score list.</p>

    <div v-if="phase !== 'done'" class="game-stage launch-stage">
      <svg viewBox="0 0 800 450" role="img" aria-label="Present launch game">
        <defs>
          <linearGradient id="launchSky" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stop-color="#0b1d3a" />
            <stop offset=".65" stop-color="#173f35" />
            <stop offset="1" stop-color="#10291f" />
          </linearGradient>
          <radialGradient id="moonGlow">
            <stop offset="0" stop-color="#fff7df" />
            <stop offset="1" stop-color="#fff7df" stop-opacity="0" />
          </radialGradient>
        </defs>
        <rect width="800" height="450" fill="url(#launchSky)" />
        <circle cx="690" cy="72" r="72" fill="url(#moonGlow)" opacity=".7" />
        <circle cx="690" cy="72" r="30" fill="#fff7df" />
        <g fill="#ffffff">
          <circle v-for="n in 36" :key="n" :cx="(n * 97 - camera * .08) % 820" :cy="24 + (n * 37) % 150" r="2" opacity=".8" />
        </g>
        <path d="M0 300 L130 230 L260 300 L390 218 L540 300 L670 238 L800 300 L800 450 L0 450 Z" fill="#16382b" opacity=".85" />
        <g v-for="marker in markers" :key="marker" :transform="`translate(${marker - camera} 0)`">
          <line x1="0" y1="360" x2="0" y2="392" stroke="#ffd681" stroke-width="3" />
          <text x="0" y="414" text-anchor="middle" fill="#ffd681" font-size="15" font-weight="800">{{ Math.round((marker - 120) / 12) }}m</text>
        </g>
        <rect x="0" :y="groundY" width="800" height="90" fill="#eaf7ff" />
        <path d="M0 360 C120 348 220 368 340 358 S560 348 800 362 L800 450 L0 450 Z" fill="#ffffff" opacity=".75" />

        <g v-for="boost in visibleBoosts" :key="boost.id" :transform="`translate(${boost.x - camera} ${boost.type === 'balloon' ? groundY - 105 : groundY})`" :opacity="boost.used ? .25 : 1">
          <template v-if="boost.type === 'trampoline'">
            <ellipse cx="0" cy="-8" rx="42" ry="10" fill="#263238" />
            <path d="M-34 -8 L-24 16 M34 -8 L24 16" stroke="#90a4ae" stroke-width="5" />
            <ellipse cx="0" cy="-12" rx="34" ry="6" fill="#4cc9f0" />
          </template>
          <template v-else-if="boost.type === 'balloon'">
            <circle cx="0" cy="-18" r="24" fill="#ff8fab" stroke="#fff7df" stroke-width="3" />
            <path d="M0 6 L-5 28 L5 28 Z" fill="#ffd681" />
            <path d="M0 28 C-8 48 8 58 0 82" fill="none" stroke="#fff7df" stroke-width="2" />
          </template>
          <template v-else-if="boost.type === 'explosive'">
            <rect x="-24" y="-34" width="48" height="34" rx="5" fill="#e63946" stroke="#fff7df" stroke-width="3" />
            <path d="M0 -34 V0 M-24 -18 H24" stroke="#ffd681" stroke-width="6" />
            <path d="M0 -34 C-8 -52 10 -54 4 -68" fill="none" stroke="#ffd681" stroke-width="4" />
          </template>
          <template v-else-if="boost.type === 'chimney'">
            <rect x="-24" y="-58" width="48" height="58" fill="#7a3b2e" stroke="#fff7df" stroke-width="3" />
            <rect x="-30" y="-66" width="60" height="12" rx="3" fill="#5b2a21" />
            <path d="M-18 -42 H18 M-18 -24 H18" stroke="#ffd9b8" stroke-width="3" opacity=".6" />
          </template>
          <template v-else>
            <ellipse cx="0" cy="-4" rx="46" ry="16" fill="#ffffff" />
            <ellipse cx="-18" cy="-14" rx="24" ry="12" fill="#ffffff" />
          </template>
        </g>

        <g :transform="`translate(${120 - camera} ${groundY})`">
          <circle cx="0" cy="-72" r="18" fill="#ffd9b8" />
          <path d="M-18 -84 L0 -112 L20 -84 Z" fill="#2f7d4f" />
          <circle cx="0" cy="-114" r="6" fill="#ffd681" />
          <rect x="-18" y="-56" width="36" height="48" rx="10" fill="#2f7d4f" />
          <path d="M14 -48 L58 -78" stroke="#ffd9b8" stroke-width="8" stroke-linecap="round" />
          <path :d="canePath" fill="none" stroke="#7a3b2e" stroke-width="14" stroke-linecap="round" opacity=".35" />
          <path :d="canePath" fill="none" stroke="#fff7df" stroke-width="11" stroke-linecap="round" />
          <path :d="canePath" fill="none" stroke="#e63946" stroke-width="11" stroke-dasharray="10 14" stroke-linecap="butt" />
        </g>

        <g :transform="`translate(${present.x - camera} ${present.y}) rotate(${present.rotation})`">
          <rect x="-18" y="-18" width="36" height="36" rx="5" fill="#e63946" stroke="#fff7df" stroke-width="3" />
          <path d="M0 -18 V18 M-18 0 H18" stroke="#ffd681" stroke-width="6" />
          <path d="M0 -18 C-14 -32 -26 -14 0 -18 C26 -14 14 -32 0 -18" fill="none" stroke="#ffd681" stroke-width="4" />
        </g>

        <circle v-for="particle in particles" :key="particle.id" :cx="particle.x - camera" :cy="particle.y" r="4" :fill="particle.color" :opacity="Math.min(1, particle.life)" />

        <text x="400" y="42" text-anchor="middle" class="launch-distance-label">DISTANCE</text>
        <text x="400" y="96" text-anchor="middle" class="launch-distance">{{ Math.round(distance) }}m</text>

        <g v-if="phase === 'angle' || phase === 'power'" :transform="`translate(${120 - camera} ${groundY - 18})`">
          <line x1="0" y1="0" :x2="Math.cos(angle * Math.PI / 180) * 110" :y2="-Math.sin(angle * Math.PI / 180) * 110" stroke="#ffd681" stroke-width="5" stroke-dasharray="8 7" />
        </g>
      </svg>

      <div class="game-hud">
        <span>Launch <strong>{{ Math.min(3, launches + (phase === 'flying' ? 0 : 1)) }}/3</strong></span>
        <span>Best <strong>{{ bestDistance }}m</strong></span>
      </div>
      <div class="launch-action">
        <button v-if="phase === 'idle'" @click="startGame"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Start</button>
        <button v-else-if="phase === 'angle' || phase === 'power'" @pointerdown.prevent="action"><component :is="phase === 'angle' ? Crosshair : Rocket" aria-hidden="true" :size="20" :stroke-width="2" />{{ phase === 'angle' ? 'Lock angle' : 'Launch!' }}</button>
        <button v-else-if="phase === 'between'" @click="nextLaunch"><ArrowRight aria-hidden="true" :size="20" :stroke-width="2" /> Next launch</button>
      </div>
      <div class="launch-meters">
        <label>Angle {{ Math.round(angle) }}°<progress :value="angle" max="70"></progress></label>
        <label>Power {{ Math.round(power) }}%<progress :value="power" max="100"></progress></label>
      </div>
      <p role="status">{{ message }}</p>
    </div>

    <div v-if="phase === 'done'" class="cookie-result stack" role="status">
      <h2>{{ verdict }}</h2>
      <p><strong>{{ bestDistance }}m</strong> best launch</p>
      <p v-if="busy">Saving your score…</p>
      <p v-else-if="result">+{{ result.added }} points! Personal best: {{ result.score }}m.</p>
      <ol v-if="shots.length" class="launch-shots">
        <li v-for="(shot, index) in shots" :key="index">Shot {{ index + 1 }}: {{ shot }}m</li>
      </ol>
    </div>

    <section class="launch-high-scores" aria-label="Launch high scores">
      <h2>Launch high scores</h2>
      <p v-if="!highScores.length">No launch high scores yet.</p>
      <ol v-else class="arcade-scores">
        <li v-for="(score, index) in highScores.slice(0, 10)" :key="`${score.name}-${score.distance}`"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ score.name }}</strong><span class="arcade-score">{{ score.distance }}m</span></li>
      </ol>
    </section>

    <p v-if="error" role="alert" class="error">{{ error }}</p>
    <div class="actions">
      <button v-if="phase === 'done'" :disabled="busy" @click="startGame"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Play again</button>
      <button v-if="phase === 'done' && error" class="secondary" :disabled="busy" @click="save"><RotateCcw aria-hidden="true" :size="20" :stroke-width="2" /> Retry saving score</button>
    </div>
  </section>
</template>
