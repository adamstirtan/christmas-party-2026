<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api, player, useAction, type Award, type Station } from './api'

const route = useRoute()
const stations = ref<Station[]>([])
const result = ref<Award>()
const { busy, error, run } = useAction()
const station = computed(() => stations.value.find(item => item.slug === route.params.slug && item.active))
const games = ['selfie', 'cookie', 'eggnog', 'ornament', 'launch', 'trivia']
const icons: Record<string, string> = { selfie: '📸', cookie: '🍪', hidden: '🔎', eggnog: '🥛', ornament: '🎄', launch: '🚀', trivia: '❄️' }
const descriptions: Record<string, string> = {
  selfie: 'Strike a pose for the party scoreboard.',
  cookie: 'Catch flying cookies with your mouth.',
  hidden: 'Find one of the secret QR codes around the house.',
  eggnog: 'Tap fast to empty bottles before time runs out.',
  ornament: 'Flip and hook ornaments on the assembly line.',
  launch: 'Launch a present and chase the lucky bounce.',
  trivia: 'Five festive questions against the clock.',
}
function load() { return run(async () => { stations.value = await api<Station[]>('stations') }) }
function claim() {
  if (!station.value || typeof route.query.token !== 'string') return
  const payload = { slug: station.value.slug, token: route.query.token }
  return run(async () => { result.value = await api<Award>('attempts', payload) })
}
watch(() => route.query.token, () => { result.value = undefined })
void load()
</script>

<template>
  <p v-if="error" role="alert" class="error">{{ error }}</p>
  <button v-if="error && !stations.length" @click="load">Retry</button>
  <template v-if="!$route.params.slug">
    <div class="games-intro">
      <p class="eyebrow">{{ player ? `Playing as ${player.name}` : 'Pick a game to get started' }}</p>
      <h1>Party games</h1>
      <p>Play in any order. Each game adds points to the party scoreboard.</p>
    </div>
    <p v-if="busy">Loading games…</p>
    <p v-else-if="!error && !stations.some(item => item.active)">No games are open yet.</p>
    <div class="cards game-cards">
      <RouterLink v-for="item in stations.filter(s => s.active)" :key="item.slug" class="card station" :to="games.includes(item.type) ? `/${item.type}` : `/station/${encodeURIComponent(item.slug)}`">
        <span class="game-icon" aria-hidden="true">{{ icons[item.type] || '✦' }}</span>
        <span class="game-copy"><strong>{{ item.name }}</strong><span>{{ descriptions[item.type] }}</span><small>Up to {{ item.points }} pts</small></span>
        <span class="game-arrow" aria-hidden="true">›</span>
      </RouterLink>
    </div>
  </template>
  <section v-else class="card stack">
    <template v-if="station">
      <p class="eyebrow">{{ icons[station.type] }} {{ station.type === 'hidden' ? 'Bonus' : 'Party game' }} · Up to {{ station.points }} pts</p>
      <h1>{{ station.name }}</h1>
      <template v-if="station.type === 'hidden'">
        <p v-if="result" role="status">{{ result.unchanged ? 'You already collected these points.' : `Found it! +${result.added} points.` }}</p>
        <p v-else-if="!$route.query.token">Find and scan one of the secret QR codes somewhere in the house.</p>
        <RouterLink v-else-if="!player" class="button" :to="{ path: '/', query: { next: $route.fullPath } }">Join to claim points</RouterLink>
        <button v-else :disabled="busy" @click="claim">Claim points</button>
      </template>
      <RouterLink v-else-if="games.includes(station.type)" class="button" :to="`/${station.type}`">Play now</RouterLink>
      <p v-else>This station type is not supported.</p>
    </template>
    <p v-else-if="busy">Loading station…</p>
    <p v-else-if="!error">This station is closed or not available.</p>
  </section>
</template>
