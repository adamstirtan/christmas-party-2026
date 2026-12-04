<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import { Heart } from '@lucide/vue'
import { api, useAction, type Award } from './api'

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
const ornaments = ref<Ornament[]>([])
const score = ref(0)
const streak = ref(0)
const bestStreak = ref(0)
const lives = ref(3)
const flash = ref('')
const result = ref<Award>()
const { busy, error, run } = useAction()
let frame = 0
let last = 0
let spawnAt = 0
let nextId = 1

const speed = computed(() => 13 + Math.min(17, score.value * 0.55))
const rawScore = computed(() => Math.min(100, score.value * 4 + Math.min(20, bestStreak.value)))
const active = computed(() => ornaments.value.filter((item) => !item.judged && item.x <= 64 && item.x >= 30).sort((a, b) => Math.abs(a.x - 47) - Math.abs(b.x - 47))[0])
const verdict = computed(() => score.value >= 25 ? 'Assembly line legend!' : score.value >= 15 ? 'Elf supervisor material.' : score.value >= 8 ? 'Solid workshop shift.' : 'The ornaments are unionizing.')

function stop() {
  cancelAnimationFrame(frame)
}

function save() {
  return run(async () => { result.value = await api<Award>('attempts', { slug: 'ornament', score: rawScore.value }) })
}

function finish() {
  stop()
  mode.value = 'done'
  if (rawScore.value > 0) void save()
}

function spawn() {
  const colors = ['#e63946', '#2a9d8f', '#f4d35e', '#7b5ea7', '#4cc9f0']
  const patterns: Ornament['pattern'][] = ['dots', 'stripes', 'star']
  ornaments.value.push({
    id: nextId++,
    x: 106,
    upsideDown: Math.random() < 0.5,
    hookPresent: Math.random() < 0.5,
    judged: false,
    color: colors[Math.floor(Math.random() * colors.length)],
    pattern: patterns[Math.floor(Math.random() * patterns.length)],
  })
}

function judge(item: Ornament) {
  item.judged = true
  item.correct = !item.upsideDown && item.hookPresent
  if (item.correct) {
    score.value++
    streak.value++
    bestStreak.value = Math.max(bestStreak.value, streak.value)
    flash.value = streak.value >= 5 ? `Streak ${streak.value}!` : 'Perfect!'
  } else {
    lives.value--
    streak.value = 0
    flash.value = item.upsideDown && !item.hookPresent ? 'Upside down and hookless!' : item.upsideDown ? 'Upside down!' : 'Missing hook!'
    if (lives.value <= 0) finish()
  }
}

function tick(now: number) {
  const dt = Math.min(0.05, (now - last) / 1000 || 0)
  last = now
  if (now >= spawnAt) {
    spawn()
    spawnAt = now + Math.max(760, 1500 - score.value * 28)
  }
  for (const item of ornaments.value) {
    item.x -= speed.value * dt
    if (!item.judged && item.x < 27) judge(item)
  }
  ornaments.value = ornaments.value.filter((item) => item.x > -12)
  if (mode.value === 'playing') frame = requestAnimationFrame(tick)
}

function start() {
  stop()
  ornaments.value = []
  score.value = 0
  streak.value = 0
  bestStreak.value = 0
  lives.value = 3
  flash.value = 'Fix the ornaments in the gold zone.'
  result.value = undefined
  error.value = ''
  nextId = 1
  last = performance.now()
  spawnAt = last + 350
  mode.value = 'playing'
  frame = requestAnimationFrame(tick)
}

function flip() {
  if (active.value) active.value.upsideDown = !active.value.upsideDown
}

function hook() {
  if (active.value) active.value.hookPresent = !active.value.hookPresent
}

onBeforeUnmount(stop)
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Station · Assembly line</p>
    <h1>Andrea’s Ornament Assembly Line</h1>
    <p>Ornaments slide in from the right. In the gold zone, flip them upright and add hooks when needed. Three mistakes ends the shift.</p>

    <div v-if="mode !== 'done'" class="game-stage ornament-stage">
      <svg viewBox="0 0 800 360" role="img" aria-label="Ornament assembly line">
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
        <g opacity=".8">
          <rect x="48" y="92" width="96" height="58" rx="8" fill="#5b3a29" />
          <rect x="64" y="108" width="64" height="10" fill="#ffd681" opacity=".65" />
          <rect x="650" y="88" width="104" height="62" rx="8" fill="#4a2f3f" />
          <rect x="668" y="104" width="68" height="10" fill="#ff8fab" opacity=".65" />
        </g>
        <rect x="246" y="92" width="272" height="190" rx="18" fill="#ffd681" opacity=".12" stroke="#ffd681" stroke-width="4" stroke-dasharray="10 8" />
        <text x="382" y="82" text-anchor="middle" fill="#ffd681" font-size="22" font-weight="800">WORK ZONE</text>
        <rect x="0" y="252" width="800" height="58" fill="#263238" />
        <line x1="0" y1="281" x2="800" y2="281" stroke="#90a4ae" stroke-width="8" stroke-dasharray="34 24" class="belt-line" />
        <rect x="0" y="310" width="800" height="50" fill="#10291f" />
        <g v-for="item in ornaments" :key="item.id" :transform="`translate(${item.x * 8} 205)`">
          <circle r="58" fill="url(#ornamentGlow)" />
          <g :transform="`rotate(${item.upsideDown ? 180 : 0})`" class="ornament-spin">
            <path v-if="item.hookPresent" d="M0 -48 C -18 -72 18 -72 0 -48" fill="none" stroke="#e8f6ff" stroke-width="6" stroke-linecap="round" />
            <rect x="-13" y="-50" width="26" height="16" rx="4" fill="#d9c27a" />
            <circle r="42" :fill="item.color" stroke="#fff7df" stroke-width="4" />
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
          <circle v-if="active?.id === item.id" r="54" fill="none" stroke="#ffd681" stroke-width="4" stroke-dasharray="8 7" />
        </g>
      </svg>
      <div class="game-hud">
        <span>Score <strong>{{ score }}</strong></span>
        <span>Streak <strong>{{ streak }}</strong></span>
        <span>Lives <span class="lives"><Heart v-for="n in lives" :key="n" aria-hidden="true" :size="16" :stroke-width="2" /></span></span>
      </div>
      <p role="status">{{ flash }}</p>
      <div class="ornament-controls">
        <button type="button" :disabled="mode !== 'playing' || !active" @pointerdown.prevent="flip">Flip</button>
        <button type="button" :disabled="mode !== 'playing' || !active" @pointerdown.prevent="hook">Hook</button>
      </div>
    </div>

    <div v-if="mode === 'done'" class="cookie-result stack" role="status">
      <h2>{{ verdict }}</h2>
      <p><strong>{{ score }}</strong> ornaments fixed</p>
      <p>Best streak {{ bestStreak }} · Score {{ rawScore }}/100</p>
      <p v-if="busy">Saving your score…</p>
      <p v-else-if="result">{{ result.unchanged ? `Personal best: ${result.score}/100.` : `+${result.added} points!` }}</p>
    </div>

    <p v-if="error" role="alert" class="error">{{ error }}</p>
    <div class="actions">
      <button v-if="mode === 'idle' || mode === 'done'" :disabled="busy" @click="start">{{ mode === 'done' ? 'Play again' : 'Start shift' }}</button>
      <button v-if="mode === 'done' && error" class="secondary" :disabled="busy" @click="save">Retry saving score</button>
    </div>
  </section>
</template>
