<script setup lang="ts">
import { computed, ref } from 'vue'
import { useRoute } from 'vue-router'
import { Blocks, CandyCane, ChevronRight, Cookie, Footprints, Gamepad2, Milk, PenLine, Play, Rocket, RotateCcw, Snowflake, Sparkles, Target, TreePine, Trophy } from '@lucide/vue'
import { api, player, useAction, type Station } from './api'

const route = useRoute()
const stations = ref<Station[]>([])
const { busy, error, run } = useAction()
const station = computed(() => stations.value.find(item => item.slug === route.params.slug && item.active))
const visibleStations = computed(() => stations.value
  .filter(item => item.active)
  .sort((a, b) => b.points - a.points))
const mainEvent = computed(() => visibleStations.value.find(item => item.type === 'nes'))
const otherStations = computed(() => visibleStations.value.filter(item => item !== mainEvent.value))
const games = ['cookie', 'eggnog', 'ornament', 'launch', 'rooftop', 'nes', 'snowball', 'tetris', 'toss']
const displayNames: Record<string, string> = { rooftop: 'Santa’s Lane Dash' }
function stationName(item: Station) { return displayNames[item.slug] ?? item.name }
const icons = { cookie: Cookie, eggnog: Milk, ornament: TreePine, launch: Rocket, rooftop: Footprints, nes: Gamepad2, snowball: Snowflake, tetris: Blocks, toss: Target }
function load() { return run(async () => { stations.value = (await api<Station[]>('stations')).filter(item => item.type !== 'selfie' && item.slug !== 'selfie') }) }
void load()
</script>

<template>
  <p v-if="!$route.params.slug" class="eyebrow">{{ player ? `Playing as ${player.name}` : 'Pick a game to get started' }}</p>
  <p v-if="error" role="alert" class="error">{{ error }}</p>
  <button v-if="error && !stations.length" @click="load"><RotateCcw aria-hidden="true" :size="20" :stroke-width="2" /> Retry</button>
  <template v-if="!$route.params.slug">
    <p v-if="!busy && !error && !visibleStations.length">No games are open yet.</p>
    <section v-if="busy && !stations.length" class="main-event skeleton" role="status" aria-label="Loading games">
      <div class="main-event-copy">
        <span class="shimmer shimmer-eyebrow" />
        <span class="shimmer shimmer-title" />
        <span class="shimmer shimmer-line" />
        <span class="shimmer shimmer-line shimmer-line-short" />
        <div class="main-event-actions">
          <span class="shimmer shimmer-button" />
          <span class="shimmer shimmer-points" />
        </div>
      </div>
    </section>
    <section v-if="mainEvent" class="main-event" aria-labelledby="main-event-title">
      <div class="main-event-copy">
        <p class="eyebrow">Featured arcade game</p>
        <h2 id="main-event-title">{{ mainEvent.name }}</h2>
        <p>You've got 2:30 to rack up as many points as you can. Go for the high score! Every play also earns a candy cane for the Christmas Movie Showdown.</p>
        <div class="main-event-actions">
          <RouterLink class="button" to="/nes"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Play now</RouterLink>
          <span>{{ mainEvent.points }} {{ mainEvent.points === 1 ? 'point' : 'points' }}</span>
        </div>
      </div>
      <Gamepad2 class="main-event-art" aria-hidden="true" :size="140" :stroke-width="1.15" />
    </section>
    <section class="other-games" aria-labelledby="activities-title">
      <h2 id="activities-title">Activities</h2>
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
      <RouterLink class="card station" to="/movies">
        <span class="game-icon"><CandyCane aria-hidden="true" :size="24" :stroke-width="1.75" /></span>
        <span class="game-details">
          <strong class="game-title">Christmas Movie Showdown</strong>
          <span class="game-points">Give candy canes to your favourite Christmas movies.</span>
        </span>
        <ChevronRight class="game-chevron" aria-hidden="true" :size="18" />
      </RouterLink>
      </nav>
    </section>
    <section v-if="busy && !stations.length" class="other-games" aria-hidden="true">
      <h2>Games</h2>
      <div class="cards game-cards">
        <div v-for="n in 8" :key="n" class="card station skeleton">
          <span class="game-icon shimmer" />
          <span class="game-details">
            <span class="shimmer shimmer-game-title" />
            <span class="shimmer shimmer-game-points" />
          </span>
        </div>
      </div>
    </section>
    <section v-if="otherStations.length" class="other-games" aria-label="Games">
      <h2 v-if="mainEvent">Games</h2>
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
      <p class="eyebrow"><component :is="icons[station.type as keyof typeof icons] || Sparkles" class="inline-icon" aria-hidden="true" :size="16" :stroke-width="2" /> Party game · {{ station.points }} pts</p>
      <h1>{{ stationName(station) }}</h1>
      <RouterLink v-if="games.includes(station.type)" class="button" :to="`/${station.type}`"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Play now</RouterLink>
      <p v-else>This station type is not supported.</p>
    </template>
    <p v-else-if="busy">Loading station…</p>
    <p v-else-if="!error">This station is closed or not available.</p>
  </section>
</template>
