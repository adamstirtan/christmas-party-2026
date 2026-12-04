<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api, player, useAction, type Award, type Station } from './api'

const route = useRoute()
const stations = ref<Station[]>([])
const result = ref<Award>()
const { busy, error, run } = useAction()
const station = computed(() => stations.value.find(item => item.slug === route.params.slug && item.active))
const games = ['selfie', 'cookie', 'eggnog', 'trivia']
const icons: Record<string, string> = { selfie: '📸', cookie: '🍪', hidden: '🔎', eggnog: '🥛', trivia: '🎄' }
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
    <p class="eyebrow">Choose a challenge</p>
    <h1>Stations</h1>
    <p v-if="busy">Loading stations…</p>
    <p v-else-if="!error && !stations.some(item => item.active)">No stations are open yet.</p>
    <div class="cards">
      <RouterLink v-for="item in stations.filter(s => s.active)" :key="item.slug" class="card station" :to="`/station/${encodeURIComponent(item.slug)}`">
        <span aria-hidden="true">{{ icons[item.type] || '✦' }}</span><strong>{{ item.name }}</strong><small>Up to {{ item.points }} pts</small>
      </RouterLink>
    </div>
  </template>
  <section v-else class="card stack">
    <template v-if="station">
      <p class="eyebrow">{{ icons[station.type] }} Station · Up to {{ station.points }} pts</p>
      <h1>{{ station.name }}</h1>
      <template v-if="station.type === 'hidden'">
        <p v-if="result" role="status">{{ result.unchanged ? 'You already collected these points.' : `Found it! +${result.added} points.` }}</p>
        <p v-else-if="!$route.query.token">Find and scan the secret QR code somewhere in the house.</p>
        <RouterLink v-else-if="!player" class="button" :to="{ path: '/', query: { next: $route.fullPath } }">Join to claim points</RouterLink>
        <button v-else :disabled="busy" @click="claim">Claim points</button>
      </template>
      <RouterLink v-else-if="games.includes(station.type)" class="button" :to="`/${station.type}`">Play now</RouterLink>
      <p v-else>This station type is not supported.</p>
    </template>
    <p v-else-if="busy">Loading station…</p>
    <p v-else-if="!error">This station is closed or not available.</p>
    <RouterLink to="/stations">All stations</RouterLink>
  </section>
</template>
