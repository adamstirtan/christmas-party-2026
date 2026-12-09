<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { CandyCane } from '@lucide/vue'
import { api, player, type Board } from './api'

const router = useRouter()

type ShootingStar = { id: number; top: number; left: number; duration: number }
type SleighPass = { id: number; top: number; duration: number; reverse: boolean }

const board = ref<Board>()
const highlights = computed(() => board.value?.events ?? [])
const shootingStars = ref<ShootingStar[]>([])
const sleighs = ref<SleighPass[]>([])
const stars = Array.from({ length: 80 }, (_, index) => ({
  id: index,
  left: Math.random() * 100,
  top: Math.random() * 62,
  size: 1 + Math.random() * 2.2,
  delay: Math.random() * 4,
}))

let nextId = 1
let starTimer = 0
let sleighTimer = 0
let highlightTimer = 0
let hadFullscreen = false
let exiting = false

async function loadHighlights() {
  try { board.value = await api<Board>('display') } catch { /* Keep the last highlights on screen. */ }
}

function exitScreensaver() {
  if (exiting) return
  exiting = true
  if (document.fullscreenElement) void document.exitFullscreen().catch(() => undefined)
  void router.push(player.value ? '/display' : '/')
}

function onKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape') exitScreensaver()
}

function onFullscreenChange() {
  if (document.fullscreenElement) hadFullscreen = true
  else if (hadFullscreen) exitScreensaver()
}

function scheduleStar(first = false) {
  starTimer = window.setTimeout(() => {
    const star: ShootingStar = {
      id: nextId++,
      top: 4 + Math.random() * 34,
      left: 45 + Math.random() * 50,
      duration: 1.1 + Math.random() * 0.9,
    }
    shootingStars.value.push(star)
    window.setTimeout(() => { shootingStars.value = shootingStars.value.filter(item => item.id !== star.id) }, star.duration * 1000 + 100)
    scheduleStar()
  }, first ? 2500 : 6000 + Math.random() * 8000)
}

function scheduleSleigh(first = false) {
  sleighTimer = window.setTimeout(() => {
    const sleigh: SleighPass = {
      id: nextId++,
      top: 8 + Math.random() * 10,
      duration: 13 + Math.random() * 5,
      reverse: Math.random() < 0.5,
    }
    sleighs.value.push(sleigh)
    window.setTimeout(() => { sleighs.value = sleighs.value.filter(item => item.id !== sleigh.id) }, sleigh.duration * 1000 + 100)
    scheduleSleigh()
  }, first ? 7000 : 28000 + Math.random() * 24000)
}

onMounted(() => {
  window.addEventListener('keydown', onKeydown)
  document.addEventListener('fullscreenchange', onFullscreenChange)
  void document.documentElement.requestFullscreen?.().catch(() => undefined)
  void loadHighlights()
  highlightTimer = window.setInterval(loadHighlights, 300000)
  scheduleStar(true)
  scheduleSleigh(true)
})

onBeforeUnmount(() => {
  window.removeEventListener('keydown', onKeydown)
  document.removeEventListener('fullscreenchange', onFullscreenChange)
  window.clearTimeout(starTimer)
  window.clearTimeout(sleighTimer)
  window.clearInterval(highlightTimer)
})
</script>

<template>
  <div class="screensaver-sky" aria-hidden="true"></div>
  <div class="screensaver-effects" aria-hidden="true">
    <span v-for="star in stars" :key="star.id" class="screensaver-star" :style="`left:${star.left}%;top:${star.top}%;width:${star.size}px;height:${star.size}px;animation-delay:${star.delay}s`"></span>
    <span v-for="star in shootingStars" :key="star.id" class="shooting-star" :style="`top:${star.top}%;left:${star.left}%;animation-duration:${star.duration}s`"></span>
    <div v-for="sleigh in sleighs" :key="sleigh.id" class="sleigh-pass" :class="{ reverse: sleigh.reverse }" :style="`top:${sleigh.top}%;animation-duration:${sleigh.duration}s`">
      <img src="/santa-sleigh.png" alt="">
    </div>
  </div>
  <div class="nav-lights screensaver-lights" aria-hidden="true"><span v-for="n in 32" :key="n" :style="`--i:${n}`"></span></div>
  <div class="screensaver-dock">
    <section class="screensaver-qr" aria-label="Join the party">
      <img class="qr" src="/join-qr.png" alt="Scan to join the party" width="400" height="400">
      <strong>Scan to join</strong>
    </section>
    <section class="screensaver-movies" aria-labelledby="screensaver-movies-title">
      <h2 id="screensaver-movies-title" class="eyebrow">Christmas Movie Showdown</h2>
      <ol v-if="board?.movieTop3?.length">
        <li v-for="(movie, index) in board.movieTop3" :key="movie.slug">
          <span class="screensaver-movie-rank">{{ index + 1 }}</span>
          <strong>{{ movie.title }}</strong>
          <span class="screensaver-movie-canes">{{ movie.canes }} <CandyCane aria-hidden="true" :size="15" /></span>
        </li>
      </ol>
      <p v-else class="marquee-empty">No candy canes yet…</p>
    </section>
    <section class="screensaver-highlights" aria-labelledby="screensaver-highlights-title">
      <h2 id="screensaver-highlights-title" class="eyebrow">Party highlights</h2>
      <div class="marquee-window">
        <div v-if="highlights.length" class="marquee-track">
          <span v-for="(item, index) in [...highlights, ...highlights]" :key="index" class="marquee-item" :aria-hidden="index >= highlights.length ? 'true' : undefined"><strong>{{ item.name }}</strong> {{ item.message }} <em>{{ item.points }} pts</em></span>
        </div>
        <p v-else class="marquee-empty">Waiting for the first score…</p>
      </div>
    </section>
  </div>
</template>
