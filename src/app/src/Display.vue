<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { api, message, type Board } from './api'
import Qr from './Qr.vue'
import { partyName } from './party'

const board = ref<Board>()
const step = ref(0)
const calibration = ref(false)
const error = ref('')
const fullscreenError = ref('')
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

async function fullscreen() {
  fullscreenError.value = ''
  try {
    if (document.fullscreenElement) await document.exitFullscreen()
    else await document.documentElement.requestFullscreen()
  } catch (cause) { fullscreenError.value = message(cause) }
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
    <div class="actions display-controls"><RouterLink class="back-link" to="/stations"><span aria-hidden="true">←</span> Games</RouterLink><button class="secondary" @click="fullscreen">Fullscreen</button><button class="secondary" :aria-pressed="calibration" @click="calibration = !calibration">Calibrate</button></div>
  </header>
  <p v-if="fullscreenError" class="error" role="alert">Fullscreen unavailable: {{ fullscreenError }}</p>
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
  <section v-if="board?.progress.length" class="progress-list" aria-label="Station progress">
    <div v-for="station in board.progress" :key="station.name"><strong>{{ station.name }}</strong><progress :value="station.completed" :max="Math.max(1, station.total)"></progress><span>{{ station.completed }}/{{ station.total }}</span></div>
  </section>
  <p class="ticker"><strong>Party highlights</strong> <span v-if="activity">{{ activity.name }} {{ activity.message }} · {{ activity.points }} pts</span><span v-else>Waiting for the first score…</span></p>
  <div v-if="calibration" class="calibration" aria-hidden="true"><i></i><i></i><i></i><i></i><div></div></div>
</template>
