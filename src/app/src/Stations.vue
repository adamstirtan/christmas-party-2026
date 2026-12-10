<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { Blocks, Camera, CandyCane, ChevronRight, Cookie, Footprints, Gamepad2, Milk, PenLine, Play, Rocket, RotateCcw, Snowflake, Sparkles, Target, TreePine, Trophy } from '@lucide/vue'
import { api, player, useAction, type Board, type Station } from './api'
import SigningSheet from './SigningSheet.vue'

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
const gameImages: Record<string, string> = { cookie: '/games/cookie.jpg', eggnog: '/games/eggnog.jpg', ornament: '/games/ornament.jpg', launch: '/games/launch.jpg', rooftop: '/games/rooftop.jpg', nes: '/games/nes.jpg', snowball: '/games/snowball.jpg', tetris: '/games/tetris.jpg', toss: '/games/toss.jpg' }
const icons = { cookie: Cookie, eggnog: Milk, ornament: TreePine, launch: Rocket, rooftop: Footprints, nes: Gamepad2, snowball: Snowflake, tetris: Blocks, toss: Target }
function load() { return run(async () => { stations.value = (await api<Station[]>('stations')).filter(item => item.type !== 'selfie' && item.slug !== 'selfie') }) }
const board = ref<Board>()
const topThree = computed(() => board.value?.leaderboard?.slice(0, 3) ?? [])
const movieLeader = computed(() => board.value?.movieTop3?.[0])
const signingOpen = ref(false)
const signed = ref(false)
const posterSlugs = ['muppet-christmas-carol', 'elf', 'die-hard', 'home-alone', 'scrooged']
type BoothPhoto = { id: string, url: string, thumbUrl: string }
const boothPhotos = ref<BoothPhoto[]>([])
async function loadBoothPhotos() {
  try {
    const res = await fetch('https://booth.adamstirtan.net/api/feed?limit=30')
    if (!res.ok) return
    const data = await res.json() as { photos?: BoothPhoto[] }
    boothPhotos.value = (data.photos ?? []).map(photo => ({
      ...photo,
      url: `https://booth.adamstirtan.net${photo.url}`,
      thumbUrl: `https://booth.adamstirtan.net${photo.thumbUrl}`,
    }))
  } catch { /* Booth offline: the band simply stays hidden. */ }
}
void loadBoothPhotos()
const boothTimer = setInterval(loadBoothPhotos, 30000)
const boothFeedWindow = ref<HTMLElement>()
let boothAutoPaused = false
let boothResumeTimer: ReturnType<typeof setTimeout> | undefined
let boothFrame = 0
let boothLastTime = 0
let boothDragStartX = 0
let boothDragStartScroll = 0
let boothDragging = false
let boothDragMoved = false
function pauseBoothAuto() {
  boothAutoPaused = true
  clearTimeout(boothResumeTimer)
}
function resumeBoothAutoSoon() {
  clearTimeout(boothResumeTimer)
  boothResumeTimer = setTimeout(() => { boothAutoPaused = false }, 3500)
}
function boothPointerDown(event: PointerEvent) {
  pauseBoothAuto()
  if (event.pointerType !== 'mouse' || !boothFeedWindow.value) return
  boothDragging = true
  boothDragMoved = false
  boothDragStartX = event.clientX
  boothDragStartScroll = boothFeedWindow.value.scrollLeft
}
function boothPointerMove(event: PointerEvent) {
  if (!boothDragging || event.pointerType !== 'mouse' || !boothFeedWindow.value) return
  const delta = event.clientX - boothDragStartX
  if (Math.abs(delta) > 6) {
    boothDragMoved = true
    boothFeedWindow.value.setPointerCapture(event.pointerId)
  }
  if (boothDragMoved) boothFeedWindow.value.scrollLeft = boothDragStartScroll - delta
}
function boothPointerEnd() {
  boothDragging = false
  resumeBoothAutoSoon()
}
function boothClick(event: MouseEvent) {
  if (!boothDragMoved) return
  event.preventDefault()
  event.stopPropagation()
  boothDragMoved = false
}
function animateBoothFeed(time: number) {
  const el = boothFeedWindow.value
  if (el && !boothAutoPaused && !window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
    const elapsed = boothLastTime ? Math.min(time - boothLastTime, 50) : 0
    el.scrollLeft += elapsed * 0.035
    const loopWidth = el.scrollWidth / 2
    if (loopWidth > 0 && el.scrollLeft >= loopWidth) el.scrollLeft -= loopWidth
  }
  boothLastTime = time
  boothFrame = requestAnimationFrame(animateBoothFeed)
}
onMounted(() => { boothFrame = requestAnimationFrame(animateBoothFeed) })
onBeforeUnmount(() => {
  clearInterval(boothTimer)
  clearTimeout(boothResumeTimer)
  cancelAnimationFrame(boothFrame)
})
void load()
void api<Board>('display').then(next => { board.value = next }).catch(() => {})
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
        <p>You’ve got 2:30 to get a high score in Super Mario Bros. 3! Every play also earns a candy cane for the Christmas Movie Showdown.</p>
        <div class="main-event-actions">
          <RouterLink class="button" to="/nes"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Play now</RouterLink>
          <span>{{ mainEvent.points }} {{ mainEvent.points === 1 ? 'point' : 'points' }}</span>
        </div>
      </div>
      <img class="main-event-art" src="/games/nes.jpg" alt="" aria-hidden="true" />
    </section>
    <section class="activities" aria-labelledby="activities-title">
      <h2 id="activities-title">Activities</h2>
      <nav class="activity-bands" aria-label="Other party activities">
        <div class="activity-band band-guestbook">
          <span class="band-copy">
            <span class="band-kicker">Before you do anything else</span>
            <strong>Sign the guestbook</strong>
            <span v-if="signed">Signed. Thanks for leaving a note.</span>
            <span v-else>Leave a note and take a festive photo for the book.</span>
            <span class="band-actions">
              <button type="button" class="band-cta" @click="signingOpen = true">Sign now <ChevronRight aria-hidden="true" :size="18" /></button>
              <RouterLink class="band-view" to="/guestbook">See who has signed</RouterLink>
            </span>
          </span>
          <span class="band-polaroid" aria-hidden="true"><PenLine :size="34" :stroke-width="1.5" /></span>
        </div>
        <RouterLink class="activity-band band-scoreboard" to="/display">
          <span class="band-copy">
            <span class="band-kicker">Live standings</span>
            <strong>View the scoreboard</strong>
            <span v-if="topThree.length" class="band-top3">
              <span v-for="(row, index) in topThree" :key="row.name">{{ index + 1 }}. {{ row.name }} · {{ row.score }} pts</span>
            </span>
            <span v-else>See who is winning and every game high score.</span>
          </span>
          <Trophy class="band-art" aria-hidden="true" :size="72" :stroke-width="1.25" />
        </RouterLink>
        <RouterLink class="activity-band band-movies" to="/movies">
          <span class="band-copy">
            <span class="band-kicker">Ten movies enter. One winner.</span>
            <strong>Christmas Movie Showdown</strong>
            <span v-if="movieLeader">Leading now: {{ movieLeader.title }} with {{ movieLeader.canes }} candy {{ movieLeader.canes === 1 ? 'cane' : 'canes' }}.</span>
            <span v-else>Give candy canes to your favourite Christmas movies.</span>
          </span>
          <span class="band-posters" aria-hidden="true">
            <img v-for="slug in posterSlugs" :key="slug" :src="`/movies/${slug}.jpg`" alt="" loading="lazy" />
          </span>
        </RouterLink>
        <a class="activity-band band-booth" href="https://booth.adamstirtan.net">
          <span class="band-copy">
            <span class="band-kicker">Strike a pose</span>
            <strong>Christmas AI Photo Booth</strong>
            <span>Take a photo and watch AI turn the background into a Christmas scene.</span>
          </span>
          <Camera class="band-booth-art" aria-hidden="true" :size="72" :stroke-width="1.25" />
        </a>
      </nav>
    </section>
    <section v-if="boothPhotos.length" class="booth-feed" aria-labelledby="booth-feed-title">
      <h2 id="booth-feed-title">From the photo booth</h2>
      <div ref="boothFeedWindow" class="booth-feed-window" @pointerdown="boothPointerDown" @pointermove="boothPointerMove" @pointerup="boothPointerEnd" @pointercancel="boothPointerEnd" @wheel.passive="pauseBoothAuto(); resumeBoothAutoSoon()" @touchstart.passive="pauseBoothAuto" @touchend.passive="resumeBoothAutoSoon" @click.capture="boothClick">
        <div class="booth-feed-track">
          <template v-for="copy in 2" :key="copy">
            <a v-for="photo in boothPhotos" :key="`${copy}-${photo.id}`" class="booth-feed-photo" :href="photo.url" target="_blank" rel="noopener noreferrer" :aria-hidden="copy === 2 || undefined" :tabindex="copy === 2 ? -1 : undefined">
              <img :src="photo.thumbUrl" alt="Christmas photo booth photo" loading="lazy" draggable="false" />
            </a>
          </template>
        </div>
      </div>
    </section>
    <section v-if="busy && !stations.length" class="other-games" aria-hidden="true">
      <h2>Games</h2>
      <div class="cards game-cards">
        <div v-for="n in 8" :key="n" class="card station skeleton">
          <span class="game-image shimmer" />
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
          <img v-if="gameImages[item.type]" class="game-image" :src="gameImages[item.type]" alt="" loading="lazy" />
          <span v-else class="game-image game-image--fallback"><component :is="icons[item.type as keyof typeof icons] || Sparkles" aria-hidden="true" :size="24" :stroke-width="1.75" /></span>
          <span class="game-details">
            <strong class="game-title">{{ stationName(item) }}</strong>
            <span class="game-points">{{ item.points }} {{ item.points === 1 ? 'point' : 'points' }}</span>
          </span>
          <ChevronRight class="game-chevron" aria-hidden="true" :size="18" />
        </RouterLink>
      </div>
    </section>
  </template>
  <SigningSheet v-if="signingOpen" @close="signingOpen = false" @signed="signingOpen = false; signed = true" />
  <section v-if="$route.params.slug" class="card stack">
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
