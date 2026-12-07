<script setup lang="ts">
import { nextTick, onMounted, ref, watch } from 'vue'
import { Play, RotateCcw } from '@lucide/vue'
import { api, message, type Award, type PersonalRow } from './api'

const props = defineProps<{
  title: string
  description: string
  game: 'cookie' | 'eggnog' | 'ornament' | 'launch' | 'rooftop' | 'snowball' | 'toss'
  idle: boolean
  done: boolean
  busy: boolean
  error: string
  award?: Award
  verdict: string
  score: string | number
  scoreLabel: string
}>()
const emit = defineEmits<{ start: []; retry: [] }>()
const playArea = ref<HTMLElement>()
const results = ref<HTMLElement>()

function reveal(area: HTMLElement) {
  const header = document.querySelector('.party-header')
  window.scrollTo({ top: window.scrollY + area.getBoundingClientRect().top - (header?.getBoundingClientRect().height ?? 0) - 8, behavior: 'instant' })
  area.focus({ preventScroll: true })
}

async function start() {
  emit('start')
  await nextTick()
  if (playArea.value && !props.idle) reveal(playArea.value)
}

type Entry = PersonalRow<{ name: string } & ({ score: number } | { distance: number })>
const scores = ref<Entry[]>([])
const scoresError = ref('')
const loadingScores = ref(false)

async function loadScores() {
  loadingScores.value = true
  scoresError.value = ''
  try { scores.value = await api<Entry[]>(`${props.game}-high-scores`) }
  catch (cause) { scoresError.value = message(cause) }
  finally { loadingScores.value = false }
}

onMounted(loadScores)
watch(() => props.award, award => { if (award) void loadScores() })
watch(() => props.done, done => { if (done && results.value) reveal(results.value) }, { flush: 'post' })
</script>

<template>
  <section class="card stack">
    <h1>{{ title }}</h1>
    <p>{{ description }}</p>
    <div ref="playArea" class="station-play" tabindex="-1" :aria-label="`${title} play area`">
      <slot />
      <div v-if="idle" class="station-start">
        <button type="button" :disabled="busy" @click="start"><Play aria-hidden="true" /> Start game</button>
      </div>
    </div>

    <section v-if="done" ref="results" class="cookie-result stack" aria-label="Game results" tabindex="-1">
      <div class="stack" role="status">
        <h2>{{ verdict }}</h2>
        <p><strong>{{ score }}</strong> {{ scoreLabel }}</p>
        <slot name="details" />
        <p v-if="busy">Saving your score…</p>
        <p v-else-if="award">+{{ award.added }} points! Personal best: {{ game === 'launch' ? `${award.score}m` : game === 'eggnog' ? `${award.score}/100` : award.score.toLocaleString() }}.</p>
      </div>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="actions">
        <button type="button" :disabled="busy" @click="start"><Play aria-hidden="true" /> Play again</button>
        <button v-if="error" class="secondary" type="button" :disabled="busy" @click="$emit('retry')"><RotateCcw aria-hidden="true" /> Retry saving score</button>
      </div>
    </section>
    <p v-else-if="error" class="error" role="alert">{{ error }}</p>

    <section class="arcade-board" aria-label="High scores">
      <header><h2>High scores</h2><span>Top 10</span></header>
      <ol v-if="scores.length" class="arcade-scores" role="list">
        <li v-for="(entry, index) in scores.slice(0, 10)" :key="entry.name" :class="{ 'arcade-score--you': entry.isYou }">
          <span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span>
          <strong>{{ entry.name }} <span v-if="entry.isYou" class="arcade-you">You</span></strong>
          <span class="arcade-score">{{ 'distance' in entry ? `${entry.distance}m` : entry.score.toLocaleString() }}</span>
        </li>
      </ol>
      <p v-if="scoresError" class="error" role="alert">{{ scores.length ? 'Showing the last update. ' : 'Could not load high scores. ' }}{{ scoresError }}</p>
      <button v-if="scoresError" class="secondary" type="button" :disabled="loadingScores" @click="loadScores">Retry loading high scores</button>
      <p v-else-if="loadingScores && !scores.length" class="arcade-empty" role="status">Loading high scores…</p>
      <p v-else-if="!scores.length" class="arcade-empty">No scores yet. Be the first name on the board.</p>
    </section>
  </section>
</template>

<style scoped>
.station-play { position: relative; display: grid; gap: .75rem; min-width: 0; }
.station-play:empty { display: none; }
.station-start { position: absolute; z-index: 3; inset: 0; display: grid; place-items: center; pointer-events: none; }
.station-start button { pointer-events: auto; }
</style>
