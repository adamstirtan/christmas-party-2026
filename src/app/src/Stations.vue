<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { ChevronRight, Cookie, Footprints, Gamepad2, Milk, PartyPopper, Play, Rocket, RotateCcw, Search, Snowflake, Sparkles, TreePine } from '@lucide/vue'
import { api, player, useAction, type Award, type Station } from './api'

const route = useRoute()
const stations = ref<Station[]>([])
const result = ref<Award>()
const { busy, error, run } = useAction()
const station = computed(() => stations.value.find(item => item.slug === route.params.slug && item.active))
const visibleStations = computed(() => {
  let hiddenShown = false
  return stations.value.filter(item => {
    if (!item.active) return false
    if (item.type !== 'hidden') return true
    if (hiddenShown) return false
    hiddenShown = true
    return true
  })
})
const games = ['cookie', 'eggnog', 'ornament', 'launch', 'rooftop', 'nes', 'snowball']
const icons = { cookie: Cookie, hidden: Search, eggnog: Milk, ornament: TreePine, launch: Rocket, rooftop: Footprints, nes: Gamepad2, snowball: Snowflake }
const descriptions: Record<string, string> = {
  cookie: 'Catch cookies. Dodge the bombs.',
  hidden: 'Somewhere in this house, a QR code is hiding.',
  eggnog: 'Tap like the eggnog owes you money.',
  ornament: 'Flip it, hook it, do not drop the streak.',
  launch: 'Send a present flying. Physics may help.',
  rooftop: 'Sprint the rooftops. Mind the chimneys.',
  nes: 'Two minutes. Three rivals. Mario 3 points race.',
  snowball: 'Stack the snowballs. Mind the wobble.',
}
const kickers: Record<string, string> = {
  cookie: 'Face game',
  hidden: 'Secret hunt',
  eggnog: 'Tap sprint',
  ornament: 'Assembly line',
  launch: 'Lucky bounce',
  rooftop: 'Endless dash',
  nes: 'Video Armageddon',
  snowball: 'Tower builder',
}
function load() { return run(async () => { stations.value = (await api<Station[]>('stations')).filter(item => item.type !== 'selfie' && item.slug !== 'selfie') }) }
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
  <button v-if="error && !stations.length" @click="load"><RotateCcw aria-hidden="true" :size="20" :stroke-width="2" /> Retry</button>
  <template v-if="!$route.params.slug">
    <div class="games-intro">
      <p class="eyebrow">{{ player ? `Playing as ${player.name}` : 'Pick a game to get started' }}</p>
      <h1>Party games</h1>
    </div>
    <p v-if="busy">Loading games…</p>
    <p v-else-if="!error && !visibleStations.length">No games are open yet.</p>
    <div class="cards game-cards">
      <RouterLink v-for="item in visibleStations" :key="item.slug" :class="['card', 'station', `station--${item.type}`]" :to="games.includes(item.type) ? `/${item.type}` : `/station/${encodeURIComponent(item.slug)}`">
        <component :is="icons[item.type as keyof typeof icons] || Sparkles" class="game-watermark" aria-hidden="true" :size="128" :stroke-width="1.5" />
        <span class="game-topline"><component :is="icons[item.type as keyof typeof icons] || Sparkles" class="game-icon" aria-hidden="true" :size="34" :stroke-width="2" /><span class="game-kicker">{{ kickers[item.type] || 'Party game' }}</span><span class="game-points">{{ item.points }} pts</span></span>
        <strong class="game-title">{{ item.name }}</strong>
        <span class="game-copy">{{ descriptions[item.type] }}</span>
        <span class="game-play">Play <ChevronRight aria-hidden="true" :size="20" :stroke-width="2" /></span>
      </RouterLink>
    </div>
  </template>
  <section v-else class="card stack">
    <template v-if="station">
      <p class="eyebrow"><component :is="icons[station.type as keyof typeof icons] || Sparkles" class="inline-icon" aria-hidden="true" :size="16" :stroke-width="2" /> {{ station.type === 'hidden' ? 'Bonus' : 'Party game' }} · {{ station.points }} pts</p>
      <h1>{{ station.name }}</h1>
      <template v-if="station.type === 'hidden'">
        <p v-if="result" role="status">{{ result.unchanged ? 'You already collected these points.' : `Found it! +${result.added} points.` }}</p>
        <p v-else-if="!$route.query.token">Find and scan one of the secret QR codes somewhere in the house.</p>
        <RouterLink v-else-if="!player" class="button" :to="{ path: '/', query: { next: $route.fullPath } }"><PartyPopper aria-hidden="true" :size="20" :stroke-width="2" /> Join to claim points</RouterLink>
        <button v-else :disabled="busy" @click="claim"><Sparkles aria-hidden="true" :size="20" :stroke-width="2" /> Claim points</button>
      </template>
      <RouterLink v-else-if="games.includes(station.type)" class="button" :to="`/${station.type}`"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Play now</RouterLink>
      <p v-else>This station type is not supported.</p>
    </template>
    <p v-else-if="busy">Loading station…</p>
    <p v-else-if="!error">This station is closed or not available.</p>
  </section>
</template>
