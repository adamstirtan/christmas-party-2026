<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import Qr from './Qr.vue'
import { partyName } from './party'

const router = useRouter()
const joinUrl = `${location.origin}/`

type ShootingStar = { id: number; top: number; left: number; duration: number }
type SleighPass = { id: number; top: number; duration: number; reverse: boolean }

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
let hadFullscreen = false
let exiting = false

function exitScreensaver() {
  if (exiting) return
  exiting = true
  if (document.fullscreenElement) void document.exitFullscreen().catch(() => undefined)
  void router.push('/display')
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
      top: 10 + Math.random() * 22,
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
  scheduleStar(true)
  scheduleSleigh(true)
})

onBeforeUnmount(() => {
  window.removeEventListener('keydown', onKeydown)
  document.removeEventListener('fullscreenchange', onFullscreenChange)
  window.clearTimeout(starTimer)
  window.clearTimeout(sleighTimer)
})
</script>

<template>
  <div class="screensaver-sky" aria-hidden="true"></div>
  <div class="screensaver-effects" aria-hidden="true">
    <span v-for="star in stars" :key="star.id" class="screensaver-star" :style="`left:${star.left}%;top:${star.top}%;width:${star.size}px;height:${star.size}px;animation-delay:${star.delay}s`"></span>
    <span v-for="star in shootingStars" :key="star.id" class="shooting-star" :style="`top:${star.top}%;left:${star.left}%;animation-duration:${star.duration}s`"></span>
    <div v-for="sleigh in sleighs" :key="sleigh.id" class="sleigh-pass" :class="{ reverse: sleigh.reverse }" :style="`top:${sleigh.top}%;animation-duration:${sleigh.duration}s`">
      <svg viewBox="0 0 300 96" role="img" aria-label="Santa's sleigh">
        <g fill="none" stroke="#ffd681" stroke-width="5" stroke-linecap="round" stroke-linejoin="round">
          <path d="M238 58c14 4 24-2 30-14M244 66c12 6 24 4 34-6" />
          <path d="M214 62l18-18 12 10-8 14z" fill="#ffd681" stroke="none" />
          <path d="M150 70c26 10 58 10 84-2M158 82c24 6 52 6 74-2" />
          <path d="M168 70l-8-22h34l10 18" fill="#ffd681" stroke="none" />
          <circle cx="188" cy="38" r="10" fill="#ffd681" stroke="none" />
          <path d="M178 34c4-10 16-12 22-4l-14 2z" fill="#ffd681" stroke="none" />
          <path d="M96 66l22-8 8 10-18 8zM52 62l24-6 8 10-22 8z" fill="#ffd681" stroke="none" />
          <path d="M104 74l-8 14M118 72l6 14M64 72l-8 14M78 70l6 14M226 66l10 12" />
          <path d="M118 56l10-14M128 42l-4-10M128 42l10-6M74 52l10-14M84 38l-4-10M84 38l10-6" />
        </g>
      </svg>
    </div>
  </div>
  <div class="nav-lights screensaver-lights" aria-hidden="true"><span v-for="n in 36" :key="n" :style="`--i:${n}`"></span></div>
  <section class="screensaver-qr" aria-label="Join the party">
    <p>{{ partyName }}</p>
    <Qr :url="joinUrl" label="Scan to join the party" />
    <strong>Scan to join</strong>
  </section>
</template>
