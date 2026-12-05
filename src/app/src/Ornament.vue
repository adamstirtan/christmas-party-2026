<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import { Anchor, ArrowRight, Heart, LogOut, Play, RefreshCw, RotateCcw } from '@lucide/vue'
import { api, useAction, type Award, type OrnamentHighScore } from './api'

interface Ornament {
  id: number
  x: number
  upsideDown: boolean
  hookPresent: boolean
  judged: boolean
  correct?: boolean
  color: string
  pattern: 'dots' | 'stripes' | 'star'
}

const mode = ref<'idle' | 'playing' | 'done'>('idle')
const current = ref<Ornament>()
const next = ref<Ornament>()
const exiting = ref<Ornament>()
const score = ref(0)
const streak = ref(0)
const bestStreak = ref(0)
const lives = ref(3)
const sliding = ref(false)
const flash = ref('')
const result = ref<Award>()
const highScores = ref<OrnamentHighScore[]>([])
const { busy, error, run } = useAction()
let frame = 0
let last = 0
let nextId = 1
let audio: AudioContext | undefined

const ready = computed(() => mode.value === 'playing' && !sliding.value && current.value?.x === 50)
const verdict = computed(() => score.value >= 40 ? 'Assembly line legend!' : score.value >= 25 ? 'Elf supervisor material.' : score.value >= 10 ? 'Solid workshop shift.' : score.value > 0 ? 'The ornaments are unionizing.' : 'Shift ended before the first ornament.')
const visible = computed(() => [exiting.value, current.value, next.value].filter((item): item is Ornament => Boolean(item)))

function stop() {
  cancelAnimationFrame(frame)
}

async function loadHighScores() {
  try { highScores.value = await api<OrnamentHighScore[]>('ornament-high-scores') } catch { highScores.value = [] }
}

function save() {
  return run(async () => { result.value = await api<Award>('attempts', { slug: 'ornament', score: score.value }); await loadHighScores() })
}

function finish() {
  stop()
  sliding.value = false
  mode.value = 'done'
  sound('finish')
  if (score.value > 0) void save()
}

function makeOrnament(x: number): Ornament {
  const colors = ['#e63946', '#2a9d8f', '#f4d35e', '#7b5ea7', '#4cc9f0']
  const patterns: Ornament['pattern'][] = ['dots', 'stripes', 'star']
  return {
    id: nextId++,
    x,
    upsideDown: Math.random() < 0.5,
    hookPresent: Math.random() < 0.5,
    judged: false,
    color: colors[Math.floor(Math.random() * colors.length)],
    pattern: patterns[Math.floor(Math.random() * patterns.length)],
  }
}

function enableAudio() {
  try {
    audio ??= new AudioContext()
    void audio.resume().catch(() => undefined)
  } catch { audio = undefined }
}

function tone(frequency: number, duration = 0.08, type: OscillatorType = 'sine', volume = 0.08, delay = 0) {
  if (!audio || audio.state !== 'running') return
  const start = audio.currentTime + delay
  const oscillator = audio.createOscillator()
  const gain = audio.createGain()
  oscillator.type = type
  oscillator.frequency.setValueAtTime(frequency, start)
  gain.gain.setValueAtTime(volume, start)
  gain.gain.exponentialRampToValueAtTime(0.001, start + duration)
  oscillator.connect(gain).connect(audio.destination)
  oscillator.onended = () => { oscillator.disconnect(); gain.disconnect() }
  oscillator.start(start)
  oscillator.stop(start + duration)
}

function noise(duration = 0.18, volume = 0.05) {
  if (!audio || audio.state !== 'running') return
  const buffer = audio.createBuffer(1, Math.ceil(audio.sampleRate * duration), audio.sampleRate)
  const samples = buffer.getChannelData(0)
  for (let i = 0; i < samples.length; i++) samples[i] = (Math.random() * 2 - 1) * (1 - i / samples.length)
  const source = audio.createBufferSource()
  const filter = audio.createBiquadFilter()
  const gain = audio.createGain()
  source.buffer = buffer
  filter.type = 'lowpass'
  filter.frequency.value = 700
  gain.gain.value = volume
  source.connect(filter).connect(gain).connect(audio.destination)
  source.onended = () => { source.disconnect(); filter.disconnect(); gain.disconnect() }
  source.start()
}

function sound(kind: 'flip' | 'hook' | 'slide' | 'correct' | 'wrong' | 'finish') {
  if (kind === 'flip') tone(520, 0.06, 'triangle', 0.06)
  else if (kind === 'hook') { tone(880, 0.05, 'square', 0.035); tone(1320, 0.07, 'sine', 0.04, 0.04) }
  else if (kind === 'slide') noise(0.28, 0.045)
  else if (kind === 'correct') { tone(740, 0.07, 'sine', 0.06); tone(1100, 0.1, 'sine', 0.05, 0.06) }
  else if (kind === 'wrong') { tone(180, 0.16, 'sawtooth', 0.06); noise(0.12, 0.035) }
  else { tone(660, 0.09, 'sine', 0.06); tone(880, 0.09, 'sine', 0.06, 0.09); tone(1320, 0.14, 'sine', 0.05, 0.18) }
}

function judge(item: Ornament) {
  item.judged = true
  item.correct = !item.upsideDown && item.hookPresent
  if (item.correct) {
    score.value++
    streak.value++
    bestStreak.value = Math.max(bestStreak.value, streak.value)
    flash.value = streak.value >= 5 ? `Streak ${streak.value}!` : 'Perfect. Slide the next one!'
    sound('correct')
  } else {
    lives.value--
    streak.value = 0
    flash.value = item.upsideDown && !item.hookPresent ? 'Upside down and hookless. Life lost.' : item.upsideDown ? 'Upside down. Life lost.' : 'Missing hook. Life lost.'
    sound('wrong')
  }
}

function slide() {
  if (!ready.value || !current.value) return
  judge(current.value)
  sound('slide')
  exiting.value = current.value
  current.value = next.value
  next.value = makeOrnament(106)
  sliding.value = true
  if (lives.value <= 0) finish()
}

function tick(now: number) {
  const dt = Math.min(0.05, (now - last) / 1000 || 0)
  last = now
  if (sliding.value) {
    const speed = 95 * dt
    if (exiting.value) exiting.value.x -= speed
    if (current.value && current.value.x > 50) current.value.x = Math.max(50, current.value.x - speed)
    if (next.value && next.value.x > 88) next.value.x = Math.max(88, next.value.x - speed)
    if (exiting.value && exiting.value.x <= -12) exiting.value = undefined
    if (current.value?.x === 50 && !exiting.value) sliding.value = false
  }
  if (mode.value === 'playing') frame = requestAnimationFrame(tick)
}

function start() {
  stop()
  enableAudio()
  score.value = 0
  streak.value = 0
  bestStreak.value = 0
  lives.value = 3
  flash.value = 'Fix the centre ornament, then slide it.'
  result.value = undefined
  error.value = ''
  nextId = 1
  current.value = makeOrnament(106)
  next.value = makeOrnament(124)
  exiting.value = undefined
  sliding.value = true
  last = performance.now()
  mode.value = 'playing'
  frame = requestAnimationFrame(tick)
}

function flip() {
  if (!ready.value || !current.value) return
  current.value.upsideDown = !current.value.upsideDown
  sound('flip')
}

function hook() {
  if (!ready.value || !current.value) return
  current.value.hookPresent = !current.value.hookPresent
  sound('hook')
}

void loadHighScores()

onBeforeUnmount(() => {
  stop()
  if (audio) void audio.close().catch(() => undefined)
})
</script>

<template>
  <section class="card stack ornament-page">
    <p class="eyebrow">Station · Assembly line</p>
    <h1>Andrea’s Ornament Assembly Line</h1>
    <p>One ornament stops in the centre. Flip it upright, add a hook if needed, then slide it. Slide too early and you lose a life. Keep going until you end your shift or run out of lives.</p>

    <div class="ornament-shift-controls">
      <button type="button" :disabled="mode === 'playing' || busy" @click="start"><Play aria-hidden="true" :size="20" :stroke-width="2" /> {{ mode === 'done' ? 'Play again' : 'Start shift' }}</button>
      <button type="button" class="secondary" :disabled="mode !== 'playing' || busy" @click="finish"><LogOut aria-hidden="true" :size="20" :stroke-width="2" /> End shift</button>
    </div>

    <div v-if="mode !== 'done'" class="game-stage ornament-stage">
      <div class="ornament-frame">
      <svg viewBox="0 0 800 360" preserveAspectRatio="xMidYMid slice" role="img" aria-label="Ornament assembly line">
        <defs>
          <linearGradient id="workshopSky" x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stop-color="#123524" />
            <stop offset="1" stop-color="#071a12" />
          </linearGradient>
          <radialGradient id="ornamentGlow">
            <stop offset="0" stop-color="#ffffff" stop-opacity=".85" />
            <stop offset=".35" stop-color="#ffffff" stop-opacity=".12" />
            <stop offset="1" stop-color="#ffffff" stop-opacity="0" />
          </radialGradient>
        </defs>
        <rect width="800" height="360" fill="url(#workshopSky)" />
        <g opacity=".55">
          <circle v-for="n in 18" :key="n" :cx="35 + n * 42" :cy="34 + (n % 3) * 12" r="5" :fill="['#ffd681', '#ff8fab', '#8ce8c3', '#9fd8ff'][n % 4]" />
          <path d="M0 52 C150 92 260 18 410 58 S650 92 800 42" fill="none" stroke="#ffd681" stroke-width="3" opacity=".55" />
        </g>
        <rect x="310" y="92" width="180" height="190" rx="18" fill="#ffd681" opacity=".12" stroke="#ffd681" stroke-width="4" stroke-dasharray="10 8" />
        <rect x="0" y="252" width="800" height="58" fill="#263238" />
        <line x1="0" y1="281" x2="800" y2="281" stroke="#90a4ae" stroke-width="8" stroke-dasharray="34 24" class="belt-line" :class="{ moving: sliding }" />
        <rect x="0" y="310" width="800" height="50" fill="#10291f" />
        <g v-for="item in visible" :key="item.id" :transform="`translate(${item.x * 8} 205)`">
          <circle r="58" fill="url(#ornamentGlow)" />
          <g class="ornament-spin" :style="{ transform: `rotate(${item.upsideDown ? 180 : 0}deg)` }">
            <path v-if="item.hookPresent" d="M0 -54 C -18 -76 18 -76 0 -54" fill="none" stroke="#fff7df" stroke-width="7" stroke-linecap="round" />
            <rect x="-16" y="-56" width="32" height="19" rx="5" fill="#d9c27a" stroke="#fff7df" stroke-width="2" />
            <path d="M-9 39 L0 56 L9 39 Z" fill="#d9c27a" stroke="#fff7df" stroke-width="2" stroke-linejoin="round" />
            <circle r="42" :fill="item.color" stroke="#fff7df" stroke-width="4" />
            <path d="M-24 -28 C-32 -8 -30 18 -18 32" fill="none" stroke="#ffffff" stroke-width="5" stroke-linecap="round" opacity=".45" />
            <g v-if="item.pattern === 'dots'" fill="#fff7df" opacity=".85">
              <circle cx="-17" cy="-10" r="5" /><circle cx="13" cy="-18" r="4" /><circle cx="18" cy="12" r="5" /><circle cx="-9" cy="20" r="4" />
            </g>
            <g v-else-if="item.pattern === 'stripes'" stroke="#fff7df" stroke-width="6" opacity=".8">
              <path d="M-34 -16 C-12 -28 12 -28 34 -16" fill="none" /><path d="M-38 8 C-12 -4 12 -4 38 8" fill="none" /><path d="M-30 28 C-10 18 10 18 30 28" fill="none" />
            </g>
            <path v-else d="M0 -24 L7 -7 L25 -7 L11 4 L16 22 L0 11 L-16 22 L-11 4 L-25 -7 L-7 -7 Z" fill="#fff7df" opacity=".9" />
            <circle cx="-15" cy="-18" r="9" fill="#ffffff" opacity=".55" />
          </g>
          <text v-if="item.judged" y="-70" text-anchor="middle" :fill="item.correct ? '#8ce8c3' : '#ffaaa5'" font-size="24" font-weight="900">{{ item.correct ? '✓' : '×' }}</text>
          <circle v-if="ready && current?.id === item.id" r="54" fill="none" stroke="#ffd681" stroke-width="4" stroke-dasharray="8 7" />
        </g>
      </svg>
      <div class="ornament-hud" aria-hidden="true">
        <span class="ornament-hud-plate">Score <strong>{{ score }}</strong> · Streak <strong>{{ streak }}</strong></span>
        <span class="ornament-hud-plate ornament-lives"><Heart v-for="n in lives" :key="n" aria-hidden="true" :size="18" :stroke-width="2" /></span>
      </div>
      </div>
      <p role="status">{{ flash }}</p>
      <div class="ornament-controls">
        <button type="button" :disabled="!ready" @pointerdown.prevent="flip"><RefreshCw aria-hidden="true" :size="20" :stroke-width="2" /> Flip</button>
        <button type="button" :disabled="!ready" @pointerdown.prevent="hook"><Anchor aria-hidden="true" :size="20" :stroke-width="2" /> Hook</button>
      </div>
      <button type="button" class="ornament-slide" :disabled="!ready" @pointerdown.prevent="slide"><ArrowRight aria-hidden="true" :size="20" :stroke-width="2" /> Slide</button>
    </div>

    <div v-if="mode === 'done'" class="cookie-result stack" role="status">
      <h2>{{ verdict }}</h2>
      <p><strong>{{ score }}</strong> ornaments finished</p>
      <p>Best streak {{ bestStreak }}</p>
      <p v-if="busy">Saving your score…</p>
      <p v-else-if="result">{{ `+${result.added} points! ${result.unchanged ? 'Personal best' : 'New personal best'}: ${result.score} ornaments.` }}</p>
    </div>

    <section class="cookie-high-scores" aria-label="Ornament Assembly Line high scores">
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
