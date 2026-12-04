<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { api, message, type Board } from './api'
import Qr from './Qr.vue'
import { partyName } from './party'

const board = ref<Board>()
const step = ref(0)
const error = ref('')
const joinUrl = `${location.origin}/`
const photo = computed(() => board.value?.photos.length ? board.value.photos[step.value % board.value.photos.length] : undefined)
const activity = computed(() => board.value?.events.length ? board.value.events[step.value % board.value.events.length] : undefined)
let polling = false
let pollTimer = 0
let rotation = 0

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
  rotation = window.setInterval(() => { step.value++ }, 6000)
})
onBeforeUnmount(() => { clearInterval(pollTimer); clearInterval(rotation) })
</script>

<template>
  <header class="display-head">
    <div><p class="eyebrow">Live party scoreboard</p><h1>{{ partyName }}</h1></div>
    <div class="actions display-controls"><RouterLink class="back-link" to="/stations"><ArrowLeft aria-hidden="true" :size="18" :stroke-width="2" /> Games</RouterLink></div>
  </header>
  <p v-if="error" class="error" role="alert">{{ board ? 'Showing the last update. ' : '' }}{{ error }}</p>
  <div class="board">
    <section class="card standings">
      <h2>Leaderboard</h2>
      <ol v-if="board?.leaderboard.length">
        <li v-for="(entry, index) in board.leaderboard.slice(0, 8)" :key="index">
          <span>{{ index + 1 }}.</span><strong>{{ entry.name }}</strong><span>{{ entry.score }} <small>pts</small></span>
        </li>
      </ol>
      <p v-else>{{ board ? 'Be the first to join!' : 'Waiting for the scoreboard…' }}</p>
    </section>
    <section class="card spotlight">
      <h2>Selfie spotlight</h2>
      <figure v-if="photo"><img :key="photo.id" :src="photo.image" :alt="`Party selfie from ${photo.name}`"><figcaption>{{ photo.name }}</figcaption></figure>
      <p v-else>Approved party photos will appear here.</p>
    </section>
    <section class="card join-qr"><h2>Scan to join</h2><Qr :url="joinUrl" :label="`Scan to join ${partyName}`" /></section>
  </div>
  <section class="card standings launch-board">
    <h2>Olivia’s Cookie Crunch high scores</h2>
    <div v-if="board?.cookieHighScores?.length" class="launch-score-cards launch-score-cards--display">
      <article v-for="score in board.cookieHighScores.slice(0, 5)" :key="`${score.name}-${score.score}`" class="launch-score-card">
        <h3>{{ score.name }}</h3>
        <strong>{{ score.score }}</strong>
      </article>
    </div>
    <p v-else>No cookie high scores yet.</p>
  </section>
  <section class="card standings launch-board">
    <h2>Andrea’s Ornament Assembly Line high scores</h2>
    <div v-if="board?.ornamentHighScores?.length" class="launch-score-cards launch-score-cards--display">
      <article v-for="score in board.ornamentHighScores.slice(0, 5)" :key="`${score.name}-${score.score}`" class="launch-score-card">
        <h3>{{ score.name }}</h3>
        <strong>{{ score.score }}</strong>
      </article>
    </div>
    <p v-else>No ornament high scores yet.</p>
  </section>
  <section class="card standings launch-board">
    <h2>Santa’s Rooftop Dash high scores</h2>
    <div v-if="board?.rooftopHighScores?.length" class="launch-score-cards launch-score-cards--display">
      <article v-for="score in board.rooftopHighScores.slice(0, 5)" :key="`${score.name}-${score.score}`" class="launch-score-card">
        <h3>{{ score.name }}</h3>
        <strong>{{ score.score }}</strong>
      </article>
    </div>
    <p v-else>No rooftop high scores yet.</p>
  </section>
  <section class="card standings launch-board">
    <h2>Video Armageddon high scores</h2>
    <div v-if="board?.nesHighScores?.length" class="launch-score-cards launch-score-cards--display">
      <article v-for="score in board.nesHighScores.slice(0, 5)" :key="`${score.name}-${score.score}`" class="launch-score-card">
        <h3>{{ score.name }}</h3>
        <strong>{{ score.score.toLocaleString() }}</strong>
      </article>
    </div>
    <p v-else>No Video Armageddon high scores yet.</p>
  </section>
  <section class="card standings launch-board">
    <h2>Adam’s Present Launch high scores</h2>
    <div v-if="board?.launchHighScores?.length" class="launch-score-cards launch-score-cards--display">
      <article v-for="score in board.launchHighScores.slice(0, 5)" :key="`${score.name}-${score.distance}`" class="launch-score-card">
        <h3>{{ score.name }}</h3>
        <strong>{{ score.distance }}m</strong>
      </article>
    </div>
    <p v-else>No launch high scores yet.</p>
  </section>
  <p class="ticker"><strong>Party highlights</strong> <span v-if="activity">{{ activity.name }} {{ activity.message }} · {{ activity.points }} pts</span><span v-else>Waiting for the first score…</span></p>
</template>
