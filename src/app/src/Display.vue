<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { Monitor, Trophy } from '@lucide/vue'
import { api, message, type Board } from './api'
import Qr from './Qr.vue'

const board = ref<Board>()
const error = ref('')
const joinUrl = `${location.origin}/`
const highlights = computed(() => board.value?.events ?? [])
const mainEventScores = computed(() => board.value?.nesHighScores?.slice(0, 10) ?? [])
const partyLeaderScore = computed(() => Math.max(1, board.value?.leaderboard[0]?.score ?? 1))
let polling = false
let pollTimer = 0

async function poll() {
  if (polling) return
  polling = true
  try { board.value = await api<Board>('display'); error.value = '' }
  catch (cause) { error.value = message(cause) }
  finally { polling = false }
}

onMounted(() => {
  void poll()
  pollTimer = window.setInterval(poll, 3000)
})
onBeforeUnmount(() => { clearInterval(pollTimer) })
</script>

<template>
  <p class="eyebrow">Live party scoreboard</p>
  <p v-if="error" class="error" role="alert">{{ board ? 'Showing the last update. ' : '' }}{{ error }}</p>
  <section class="main-event main-event--scores" aria-labelledby="main-event-title">
    <div class="main-event-copy">
      <p class="eyebrow">Main event · Top 10</p>
      <h2 id="main-event-title">Video Armageddon</h2>
    </div>
    <img class="main-event-glove" src="/power-glove-loading.png" alt="" aria-hidden="true" />
    <ol v-if="mainEventScores.length" class="arcade-scores" role="list">
      <li v-for="(score, index) in mainEventScores" :key="`${score.name}-${score.score}`">
        <span class="arcade-rank" :aria-label="`Rank ${index + 1}`">{{ String(index + 1).padStart(2, '0') }}</span>
        <strong>{{ score.name }}</strong><span class="arcade-score">{{ score.score.toLocaleString() }}</span>
      </li>
    </ol>
    <p v-else>{{ board ? 'No scores yet. Who will be The Wizard?' : 'Waiting for main event scores…' }}</p>
  </section>
  <div class="board">
    <section class="card standings party-leaderboard">
      <p class="eyebrow">Party points</p>
      <h2>Leaderboard</h2>
      <ol v-if="board?.leaderboard.length">
        <li v-for="(entry, index) in board.leaderboard.slice(0, 10)" :key="index" :class="`party-rank-${index + 1}`">
          <span class="party-rank">{{ String(index + 1).padStart(2, '0') }}</span>
          <span class="party-player"><strong>{{ entry.name }}</strong><span class="party-bar"><span :style="{ width: `${Math.max(6, entry.score / partyLeaderScore * 100)}%` }"></span></span></span>
          <span class="party-points">{{ entry.score }} <small>pts</small></span>
        </li>
      </ol>
      <p v-else>{{ board ? 'Be the first to join!' : 'Waiting for the scoreboard…' }}</p>
    </section>
    <section class="card join-qr"><h2>Join game</h2><Qr :url="joinUrl" label="Join game" /><RouterLink class="button secondary" to="/screensaver"><Monitor aria-hidden="true" :size="20" :stroke-width="2" /> TV screensaver</RouterLink></section>
  </div>
  <div class="marquee-banner" aria-label="Party highlights">
    <span class="marquee-label">Party highlights</span>
    <div class="marquee-window">
      <div v-if="highlights.length" class="marquee-track">
        <span v-for="(item, index) in [...highlights, ...highlights]" :key="index" class="marquee-item"><strong>{{ item.name }}</strong> {{ item.message }} <em>{{ item.points }} pts</em></span>
      </div>
      <p v-else class="marquee-empty">Waiting for the first score…</p>
    </div>
  </div>
  <section class="arcade-board">
    <header><h2>Olivia’s Cookie Crunch</h2><span>Top 10</span></header>
    <ol v-if="board?.cookieHighScores?.length" class="arcade-scores">
      <li v-for="(score, index) in board.cookieHighScores.slice(0, 10)" :key="`${score.name}-${score.score}`"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ score.name }}</strong><span class="arcade-score">{{ score.score }}</span></li>
    </ol>
    <p v-else class="arcade-empty">No scores yet. Be the first name on the board.</p>
  </section>
  <section class="arcade-board">
    <header><h2>Jack’s Chug Challenge</h2><span>Top 10</span></header>
    <ol v-if="board?.eggnogHighScores?.length" class="arcade-scores">
      <li v-for="(score, index) in board.eggnogHighScores.slice(0, 10)" :key="`${score.name}-${score.score}`"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ score.name }}</strong><span class="arcade-score">{{ score.score }}</span></li>
    </ol>
    <p v-else class="arcade-empty">No scores yet. Be the first name on the board.</p>
  </section>
  <section class="arcade-board">
    <header><h2>Andrea’s Ornament Assembly Line</h2><span>Top 10</span></header>
    <ol v-if="board?.ornamentHighScores?.length" class="arcade-scores">
      <li v-for="(score, index) in board.ornamentHighScores.slice(0, 10)" :key="`${score.name}-${score.score}`"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ score.name }}</strong><span class="arcade-score">{{ score.score }}</span></li>
    </ol>
    <p v-else class="arcade-empty">No scores yet. Be the first name on the board.</p>
  </section>
  <section class="arcade-board">
    <header><h2>Santa’s Rooftop Dash</h2><span>Top 10</span></header>
    <ol v-if="board?.rooftopHighScores?.length" class="arcade-scores">
      <li v-for="(score, index) in board.rooftopHighScores.slice(0, 10)" :key="`${score.name}-${score.score}`"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ score.name }}</strong><span class="arcade-score">{{ score.score.toLocaleString() }}</span></li>
    </ol>
    <p v-else class="arcade-empty">No scores yet. Be the first name on the board.</p>
  </section>
  <section class="arcade-board">
    <header><h2>Snowball Stack</h2><span>Top 10</span></header>
    <ol v-if="board?.snowballHighScores?.length" class="arcade-scores">
      <li v-for="(score, index) in board.snowballHighScores.slice(0, 10)" :key="`${score.name}-${score.score}`"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ score.name }}</strong><span class="arcade-score">{{ score.score }}</span></li>
    </ol>
    <p v-else class="arcade-empty">No scores yet. Be the first name on the board.</p>
  </section>
  <section class="arcade-board">
    <header><h2>Tetris Lines</h2><span>Top 10</span></header>
    <ol v-if="board?.tetrisHighScores?.length" class="arcade-scores">
      <li v-for="(score, index) in board.tetrisHighScores.slice(0, 10)" :key="`${score.name}-${score.score}`"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ score.name }}</strong><span class="arcade-score">{{ Math.floor(score.score / 1000000) }} lines</span></li>
    </ol>
    <p v-else class="arcade-empty">No scores yet. Be the first name on the board.</p>
  </section>
  <section class="arcade-board">
    <header><h2>Adam’s Present Launch</h2><span>Top 10</span></header>
    <ol v-if="board?.launchHighScores?.length" class="arcade-scores">
      <li v-for="(score, index) in board.launchHighScores.slice(0, 10)" :key="`${score.name}-${score.distance}`"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ score.name }}</strong><span class="arcade-score">{{ score.distance }}m</span></li>
    </ol>
    <p v-else class="arcade-empty">No scores yet. Be the first name on the board.</p>
  </section>
</template>
