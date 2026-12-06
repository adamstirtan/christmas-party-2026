<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { Blocks, ChevronRight, Cookie, Footprints, Gamepad2, Milk, PartyPopper, Play, Rocket, RotateCcw, Search, Snowflake, Sparkles, TreePine } from '@lucide/vue'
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
  }).sort((a, b) => b.points - a.points)
})
const mainEvent = computed(() => visibleStations.value.find(item => item.type === 'nes'))
const otherStations = computed(() => visibleStations.value.filter(item => item !== mainEvent.value))
const games = ['cookie', 'eggnog', 'ornament', 'launch', 'rooftop', 'nes', 'snowball', 'tetris']
const icons = { cookie: Cookie, hidden: Search, eggnog: Milk, ornament: TreePine, launch: Rocket, rooftop: Footprints, nes: Gamepad2, snowball: Snowflake, tetris: Blocks }
const meterBars = 5
const pointsScale = computed(() => Math.max(10, ...visibleStations.value.map(item => item.points)))
function filledBars(points: number) { return Math.ceil(points / pointsScale.value * meterBars) }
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
  <p v-if="!$route.params.slug" class="eyebrow">{{ player ? `Playing as ${player.name}` : 'Pick a game to get started' }}</p>
  <p v-if="error" role="alert" class="error">{{ error }}</p>
  <button v-if="error && !stations.length" @click="load"><RotateCcw aria-hidden="true" :size="20" :stroke-width="2" /> Retry</button>
  <template v-if="!$route.params.slug">
    <div v-if="busy" class="games-loading" role="status" aria-label="Loading games">
      <img src="/power-glove-loading.png" alt="" />
    </div>
    <p v-else-if="!error && !visibleStations.length">No games are open yet.</p>
    <section v-if="mainEvent" class="main-event" aria-labelledby="main-event-title">
      <div class="main-event-copy">
        <p class="eyebrow">The main event</p>
        <h2 id="main-event-title">{{ mainEvent.name }}</h2>
        <p>One controller. One high score to beat. Are you The Wizard?</p>
        <div class="main-event-actions">
          <RouterLink class="button" to="/nes">Play Video Armageddon <ChevronRight aria-hidden="true" :size="18" /></RouterLink>
          <span>{{ mainEvent.points }} {{ mainEvent.points === 1 ? 'point' : 'points' }}</span>
        </div>
      </div>
      <Gamepad2 class="main-event-art" aria-hidden="true" :size="140" :stroke-width="1.15" />
    </section>
    <section v-if="otherStations.length" class="other-games" aria-label="Other party games">
      <h2 v-if="mainEvent">More party games</h2>
      <div class="cards game-cards">
        <RouterLink v-for="item in otherStations" :key="item.slug" :class="['card', 'station', `station--${item.type}`]" :to="games.includes(item.type) ? `/${item.type}` : `/station/${encodeURIComponent(item.slug)}`">
          <span class="game-icon"><component :is="icons[item.type as keyof typeof icons] || Sparkles" aria-hidden="true" :size="24" :stroke-width="1.75" /></span>
          <span class="game-details">
            <strong class="game-title">{{ item.name }}</strong>
            <span class="game-points">
              <span class="game-meter" aria-hidden="true">
                <span v-for="bar in meterBars" :key="bar" :class="{ 'game-meter-filled': bar <= filledBars(item.points) }" :style="{ '--bar': bar }"></span>
              </span>
              {{ item.points }} {{ item.points === 1 ? 'point' : 'points' }}
            </span>
          </span>
          <ChevronRight class="game-chevron" aria-hidden="true" :size="18" />
        </RouterLink>
      </div>
    </section>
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
