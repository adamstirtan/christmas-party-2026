<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import { Heart, Play, RotateCcw, Snowflake } from '@lucide/vue'
import { api, useAction, type Award, type SnowballHighScore } from './api'

interface Layer { x: number; width: number }

const mode = ref<'idle' | 'swinging' | 'dropping' | 'done'>('idle')
const layers = ref<Layer[]>([])
const lives = ref(3)
const streak = ref(0)
const message = ref('Drop each snowball onto the tower. Clean drops keep the tower wide.')
const result = ref<Award>()
const highScores = ref<SnowballHighScore[]>([])
const { busy, error, run } = useAction()

const groundY = 470
const layerH = 34
const ball = ref({ x: 400, y: 300, vy: 0, width: 220 })
const wind = ref(0)
let frame = 0
let last = 0
let swingTime = 0
let audio: AudioContext | undefined

const height = computed(() => layers.value.length)
const topLayer = computed<Layer>(() => layers.value[layers.value.length - 1] ?? { x: 400, width: 220 })
const towerTopY = computed(() => groundY - layers.value.length * layerH)
const camera = computed(() => Math.max(0, (layers.value.length - 6) * layerH))
const displayTopY = computed(() => towerTopY.value + camera.value)
const verdict = computed(() => height.value >= 20 ? 'Snowman skyscraper!' : height.value >= 12 ? 'Towering snowman.' : height.value >= 6 ? 'Respectable snowman.' : height.value > 0 ? 'A humble snowball pile.' : 'The tower toppled early.')

function stop() { cancelAnimationFrame(frame) }

async function loadHighScores() {
  try { highScores.value = await api<SnowballHighScore[]>('snowball-high-scores') } catch { highScores.value = [] }
}

function save() {
  return run(async () => { result.value = await api<Award>('attempts', { slug: 'snowball', score: height.value }); await loadHighScores() })
}

function sound(kind: 'drop' | 'perfect' | 'miss' | 'finish') {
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
    if (kind === 'drop') tone(190, 80, .14, 'sine', .16)
    else if (kind === 'perfect') { tone(760, 760, .08, 'sine', .08); tone(1140, 1140, .12, 'sine', .07, .07) }
    else if (kind === 'miss') tone(220, 70, .25, 'sawtooth', .08)
    else { tone(660, 660, .1, 'sine', .08); tone(880, 880, .1, 'sine', .08, .1); tone(1320, 1320, .16, 'sine', .07, .2) }
  } catch { /* Sound is optional. */ }
}

function nextBall() {
  wind.value = Math.round((Math.random() * 2 - 1) * Math.min(22, 6 + layers.value.length * 1.5))
  ball.value = { x: 400, y: displayTopY.value - 110, vy: 0, width: topLayer.value.width }
  swingTime = Math.random() * Math.PI
  mode.value = 'swinging'
}

function start() {
  stop()
  layers.value = [{ x: 400, width: 220 }]
  lives.value = 3
  streak.value = 0
  result.value = undefined
  error.value = ''
  message.value = 'Tap Drop when the snowball is over the tower.'
  nextBall()
  last = performance.now()
  frame = requestAnimationFrame(tick)
}

function finish() {
  stop()
  mode.value = 'done'
  sound('finish')
  void save()
}

function land() {
  const top = topLayer.value
  const left = Math.max(ball.value.x - ball.value.width / 2, top.x - top.width / 2)
  const right = Math.min(ball.value.x + ball.value.width / 2, top.x + top.width / 2)
  const overlap = right - left
  if (overlap <= 12) {
    lives.value--
    streak.value = 0
    sound('miss')
    message.value = lives.value > 0 ? `Missed the tower. ${lives.value} ${lives.value === 1 ? 'life' : 'lives'} left.` : 'The tower toppled.'
    if (lives.value <= 0) { finish(); return }
    nextBall()
    return
  }
  const perfect = Math.abs(ball.value.x - top.x) <= 9
  if (perfect) {
    streak.value++
    layers.value.push({ x: top.x, width: Math.min(220, top.width + 6) })
    sound('perfect')
    message.value = streak.value >= 3 ? `Perfect streak ${streak.value}!` : 'Perfect drop!'
  } else {
    streak.value = 0
    layers.value.push({ x: (left + right) / 2, width: overlap })
    sound('drop')
    message.value = 'Stacked. The next one swings faster.'
  }
  nextBall()
}

function drop() {
  if (mode.value !== 'swinging') return
  ball.value.x += wind.value
  ball.value.vy = 0
  mode.value = 'dropping'
}

function tick(now: number) {
  const dt = Math.min(0.033, (now - last) / 1000 || 0)
  last = now
  if (mode.value === 'swinging') {
    swingTime += dt * (1.7 + layers.value.length * 0.14)
    ball.value.x = 400 + Math.sin(swingTime) * 235
    ball.value.y = displayTopY.value - 110
  } else if (mode.value === 'dropping') {
    ball.value.vy += 1500 * dt
    ball.value.y += ball.value.vy * dt
    if (ball.value.y + 15 >= displayTopY.value) {
      ball.value.y = displayTopY.value - 15
      land()
      if ((mode.value as string) === 'done') return
    }
  }
  if (mode.value === 'swinging' || mode.value === 'dropping') frame = requestAnimationFrame(tick)
}

void loadHighScores()
onBeforeUnmount(() => { stop(); if (audio) void audio.close().catch(() => undefined) })
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Station · Tower builder</p>
    <h1>Snowball Stack</h1>
    <p>Drop each snowball onto the tower. Clean drops keep it wide, sloppy drops shave the edges, and the swing speeds up as you climb. Playing earns 2 points, and your tallest tower goes on the high-score list.</p>

    <div v-if="mode !== 'done'" class="game-stage snowball-stage">
      <svg viewBox="0 0 800 520" role="img" aria-label="Snowball stacking game">
        <defs>
          <linearGradient id="snowballSky" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stop-color="#0b1d3a" />
            <stop offset=".65" stop-color="#173f35" />
            <stop offset="1" stop-color="#10291f" />
          </linearGradient>
        </defs>
        <rect width="800" height="520" fill="url(#snowballSky)" />
        <g fill="#ffffff">
          <circle v-for="n in 34" :key="n" :cx="(n * 97) % 820" :cy="24 + (n * 37) % 150" r="2" opacity=".8" />
        </g>
        <g :transform="`translate(0 ${camera})`">
          <rect x="0" :y="groundY" width="800" height="50" fill="#eaf7ff" />
          <g v-for="(layer, index) in layers" :key="index">
            <rect :x="layer.x - layer.width / 2" :y="groundY - index * layerH - 32" :width="layer.width" height="30" rx="10" fill="#ffffff" stroke="#cfe8ff" stroke-width="3" />
            <rect :x="layer.x - layer.width / 2 + 8" :y="groundY - index * layerH - 28" :width="Math.max(0, layer.width / 3)" height="6" rx="3" fill="#ffffff" opacity=".9" />
            <line :x1="layer.x - layer.width / 2" :y1="groundY - index * layerH - 30" :x2="layer.x - layer.width / 2" :y2="groundY - index * layerH - 4" stroke="#9fd8ff" stroke-width="2" />
            <line :x1="layer.x + layer.width / 2" :y1="groundY - index * layerH - 30" :x2="layer.x + layer.width / 2" :y2="groundY - index * layerH - 4" stroke="#9fd8ff" stroke-width="2" />
          </g>
          <g v-if="layers.length > 2">
            <circle :cx="topLayer.x - 12" :cy="towerTopY - 20" r="4" fill="#263238" />
            <circle :cx="topLayer.x + 12" :cy="towerTopY - 20" r="4" fill="#263238" />
            <path :d="`M${topLayer.x} ${towerTopY - 14} l26 5 l-26 5 z`" fill="#ff8c42" />
          </g>
        </g>
        <line x1="400" y1="0" :x2="ball.x" :y2="ball.y - 15" stroke="#ffd681" stroke-width="4" stroke-dasharray="8 7" />
        <rect :x="ball.x - ball.width / 2" :y="ball.y - 15" :width="ball.width" height="30" rx="10" fill="#ffffff" stroke="#cfe8ff" stroke-width="3" />
        <text x="400" y="42" text-anchor="middle" class="launch-distance-label">HEIGHT</text>
        <text x="400" y="96" text-anchor="middle" class="launch-distance">{{ height }}</text>
      </svg>
      <div class="game-hud">
        <span>Height <strong>{{ height }}</strong></span>
        <span>Wind <strong>{{ wind > 0 ? `→ ${wind}` : wind < 0 ? `← ${-wind}` : 'calm' }}</strong></span>
        <span class="ornament-lives"><Heart v-for="n in lives" :key="n" aria-hidden="true" :size="18" :stroke-width="2" /></span>
      </div>
      <div class="launch-action">
        <button v-if="mode === 'idle'" @click="start"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Start</button>
        <button v-else :disabled="mode !== 'swinging'" @pointerdown.prevent="drop"><Snowflake aria-hidden="true" :size="20" :stroke-width="2" /> Drop</button>
      </div>
      <p role="status">{{ message }}</p>
    </div>

    <div v-if="mode === 'done'" class="cookie-result stack" role="status">
      <h2>{{ verdict }}</h2>
      <p><strong>{{ height }}</strong> snowballs stacked</p>
      <p v-if="busy">Saving your score…</p>
      <p v-else-if="result">+{{ result.added }} points! Personal best: {{ result.score }}.</p>
      <button :disabled="busy" @click="start"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Play again</button>
    </div>

    <section class="cookie-high-scores" aria-label="Snowball Stack high scores">
      <h2>High scores</h2>
      <ol v-if="highScores.length" class="arcade-scores">
        <li v-for="(entry, index) in highScores.slice(0, 10)" :key="`${entry.name}-${entry.score}`"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ entry.name }}</strong><span class="arcade-score">{{ entry.score }}</span></li>
      </ol>
      <p v-else>No high scores yet.</p>
    </section>

    <p v-if="error" role="alert" class="error">{{ error }}</p>
    <div v-if="mode === 'done' && error" class="actions">
      <button class="secondary" :disabled="busy" @click="save"><RotateCcw aria-hidden="true" :size="20" :stroke-width="2" /> Retry saving score</button>
    </div>
  </section>
</template>
