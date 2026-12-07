<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { Blocks, ChevronRight, Cookie, Footprints, Gamepad2, Milk, PartyPopper, PenLine, Play, Rocket, RotateCcw, Search, Snowflake, Sparkles, Target, TreePine, Trophy } from '@lucide/vue'
import { api, player, useAction, type Award, type Station } from './api'

const route = useRoute()
const stations = ref<Station[]>([])
const result = ref<Award>()
const { busy, error, run } = useAction()
const station = computed(() => stations.value.find(item => item.slug === route.params.slug && item.active))
const visibleStations = computed(() => stations.value
  .filter(item => item.active && item.type !== 'hidden')
  .sort((a, b) => b.points - a.points))
const mainEvent = computed(() => visibleStations.value.find(item => item.type === 'nes'))
const otherStations = computed(() => visibleStations.value.filter(item => item !== mainEvent.value))
const games = ['cookie', 'eggnog', 'ornament', 'launch', 'rooftop', 'nes', 'snowball', 'tetris', 'toss']
const displayNames: Record<string, string> = { rooftop: 'Santa’s Lane Dash' }
function stationName(item: Station) { return displayNames[item.slug] ?? item.name }
const icons = { cookie: Cookie, hidden: Search, eggnog: Milk, ornament: TreePine, launch: Rocket, rooftop: Footprints, nes: Gamepad2, snowball: Snowflake, tetris: Blocks, toss: Target }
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
        <p class="eyebrow">Featured arcade game</p>
        <h2 id="main-event-title">{{ mainEvent.name }}</h2>
        <p>You've got 2:30 to rack up as many points as you can. Go for the high score!</p>
        <div class="main-event-actions">
          <RouterLink class="button" to="/nes"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Play now</RouterLink>
          <span>{{ mainEvent.points }} {{ mainEvent.points === 1 ? 'point' : 'points' }}</span>
        </div>
      </div>
      <Gamepad2 class="main-event-art" aria-hidden="true" :size="140" :stroke-width="1.15" />
    </section>
    <nav class="cards game-cards" aria-label="Other party activities">
      <RouterLink class="card station" :to="{ path: '/guestbook', query: { sign: '1' } }">
        <span class="game-icon"><PenLine aria-hidden="true" :size="24" :stroke-width="1.75" /></span>
        <span class="game-details">
          <strong class="game-title">Sign the guestbook</strong>
          <span class="game-points">Leave a note and take a festive photo.</span>
        </span>
        <ChevronRight class="game-chevron" aria-hidden="true" :size="18" />
      </RouterLink>
      <RouterLink class="card station" to="/display">
        <span class="game-icon"><Trophy aria-hidden="true" :size="24" :stroke-width="1.75" /></span>
        <span class="game-details">
          <strong class="game-title">View the scoreboard</strong>
          <span class="game-points">See the live standings and game high scores.</span>
        </span>
        <ChevronRight class="game-chevron" aria-hidden="true" :size="18" />
      </RouterLink>
    </nav>
    <section v-if="otherStations.length" class="other-games" aria-label="Party games">
      <h2 v-if="mainEvent">Party games</h2>
      <div class="cards game-cards">
        <RouterLink v-for="item in otherStations" :key="item.slug" :class="['card', 'station', `station--${item.type}`]" :to="games.includes(item.type) ? `/${item.type}` : `/station/${encodeURIComponent(item.slug)}`">
          <span class="game-icon"><component :is="icons[item.type as keyof typeof icons] || Sparkles" aria-hidden="true" :size="24" :stroke-width="1.75" /></span>
          <span class="game-details">
            <strong class="game-title">{{ stationName(item) }}</strong>
            <span class="game-points">{{ item.points }} {{ item.points === 1 ? 'point' : 'points' }}</span>
          </span>
          <ChevronRight class="game-chevron" aria-hidden="true" :size="18" />
        </RouterLink>
      </div>
    </section>
  </template>
  <section v-else class="card stack">
    <template v-if="station">
      <p class="eyebrow"><component :is="icons[station.type as keyof typeof icons] || Sparkles" class="inline-icon" aria-hidden="true" :size="16" :stroke-width="2" /> {{ station.type === 'hidden' ? 'Bonus' : 'Party game' }} · {{ station.points }} pts</p>
      <h1>{{ stationName(station) }}</h1>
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
