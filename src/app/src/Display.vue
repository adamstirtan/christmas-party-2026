<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { CandyCane } from '@lucide/vue'
import { api, message, player, updatePlayerPoints, type Board } from './api'

const scoreboards = [
  { key: 'leaderboard', title: 'Leaderboard' },
  { key: 'cookieHighScores', title: 'Olivia’s Cookie Crunch' },
  { key: 'eggnogHighScores', title: 'Jack’s Chug Challenge' },
  { key: 'ornamentHighScores', title: 'Andrea’s Ornament Assembly Line' },
  { key: 'rooftopHighScores', title: 'Santa’s Lane Dash' },
  { key: 'snowballHighScores', title: 'Snowball Stack' },
  { key: 'tetrisHighScores', title: 'Tetris Lines' },
  { key: 'tossHighScores', title: 'Snowball Toss' },
  { key: 'launchHighScores', title: 'Adam’s Present Launch' },
] as const
type ScoreboardKey = typeof scoreboards[number]['key']

function formatScore(key: ScoreboardKey, row: Board[ScoreboardKey][number]) {
  if ('distance' in row) return `${row.distance}m`
  if (key === 'leaderboard') return `${row.score} pts`
  if (key === 'tetrisHighScores') return `${Math.floor(row.score / 1000000)} lines`
  if (key === 'rooftopHighScores') return `${row.score.toLocaleString()}m`
  if (key === 'tossHighScores') return row.score.toLocaleString()
  return row.score
}

const board = ref<Board>()
const error = ref('')
const mainEventScores = computed(() => board.value?.nesHighScores?.slice(0, 10) ?? [])
let polling = false
let active = true

async function poll() {
  if (polling) return
  const session = player.value
  polling = true
  try {
    const next = await api<Board>('display')
    if (!active || player.value !== session) return
    board.value = next
    updatePlayerPoints(next.leaderboard)
    error.value = ''
  } catch (cause) {
    if (active && player.value === session) error.value = message(cause)
  }
  finally { polling = false }
}

watch(player, () => {
  board.value = undefined
  error.value = ''
  if (player.value) void poll()
}, { immediate: true })
const pollTimer = window.setInterval(poll, 3000)
onBeforeUnmount(() => {
  active = false
  clearInterval(pollTimer)
})
</script>

<template>
  <p class="eyebrow">Live party scoreboard</p>
  <p v-if="error" class="error" role="alert">{{ board ? 'Showing the last update. ' : '' }}{{ error }}</p>
  <section class="main-event main-event--scores" aria-labelledby="main-event-title">
    <div class="main-event-copy">
      <p class="eyebrow">Main event</p>
      <h2 id="main-event-title">Video Armageddon</h2>
    </div>
    <img class="main-event-glove" src="/power-glove-loading.png" alt="" aria-hidden="true" />
    <ol v-if="mainEventScores.length" class="arcade-scores" role="list">
      <li v-for="(score, index) in mainEventScores" :key="score.name" :class="{ 'arcade-score--you': score.isYou }">
        <span class="arcade-rank" :aria-label="`Rank ${index + 1}`">{{ String(index + 1).padStart(2, '0') }}</span>
        <strong>{{ score.name }} <span v-if="score.isYou" class="arcade-you">You</span></strong>
        <span class="arcade-score">{{ score.score.toLocaleString() }}</span>
      </li>
    </ol>
    <p v-else>{{ board ? 'No scores yet. Who will be The Wizard?' : 'Waiting for main event scores…' }}</p>
  </section>
  <section class="arcade-board movie-board" aria-labelledby="movie-vote-title">
    <header><h2 id="movie-vote-title">Christmas Movie Showdown</h2><span>Top 3</span></header>
    <ol v-if="board?.movieTop3?.length" class="arcade-scores" role="list">
      <li v-for="(movie, index) in board.movieTop3" :key="movie.slug">
        <span class="arcade-rank" :aria-label="`Rank ${index + 1}`">{{ String(index + 1).padStart(2, '0') }}</span>
        <strong>{{ movie.title }}</strong>
        <span class="arcade-score movie-canes">{{ movie.canes }} <CandyCane aria-hidden="true" :size="16" /></span>
      </li>
    </ol>
    <p v-else class="arcade-empty">No candy canes yet. Vote for your favourite Christmas movie.</p>
  </section>
  <section v-for="{ key, title } in scoreboards" :key="key" class="arcade-board" :aria-labelledby="`${key}-title`">
    <header><h2 :id="`${key}-title`">{{ title }}</h2></header>
    <ol v-if="board?.[key]?.length" class="arcade-scores" role="list">
      <li v-for="(row, index) in board[key].slice(0, 10)" :key="row.name" :class="{ 'arcade-score--you': row.isYou }">
        <span class="arcade-rank" :aria-label="`Rank ${index + 1}`">{{ String(index + 1).padStart(2, '0') }}</span>
        <strong>{{ row.name }} <span v-if="row.isYou" class="arcade-you">You</span></strong>
        <span class="arcade-score">{{ formatScore(key, row) }}</span>
      </li>
    </ol>
    <p v-else-if="key === 'leaderboard'" class="arcade-empty">{{ board ? 'Be the first to join!' : 'Waiting for the scoreboard…' }}</p>
    <p v-else class="arcade-empty">No scores yet. Be the first name on the board.</p>
  </section>
</template>
