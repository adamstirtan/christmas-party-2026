<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import { api, useAction, type Award } from './api'
import GameStation from './GameStation.vue'

const duration = 15
const tapsPerBottle = 12
const targetBottles = 6
const mode = ref<'idle' | 'playing' | 'done'>('idle')
const seconds = ref(duration)
const taps = ref(0)
const bottles = ref(0)
const bottleTaps = ref(0)
const gulp = ref(0)
const result = ref<Award>()
const { busy, error, run } = useAction()
let frame = 0
let started = 0
let lastTap = 0

const bottlePercent = computed(() => Math.round((bottleTaps.value / tapsPerBottle) * 100))
const rawScore = computed(() => Math.min(100, Math.round(((bottles.value + bottleTaps.value / tapsPerBottle) / targetBottles) * 100)))
const verdict = computed(() => bottles.value >= 6 ? 'Eggnog legend!' : bottles.value >= 4 ? 'Bottle stacker!' : bottles.value >= 2 ? 'Holiday sipper!' : bottles.value >= 1 ? 'First bottle down!' : 'The eggnog wins this round.')
const stack = computed(() => Array.from({ length: bottles.value }, (_, index) => index))
const bottleImages = ['/chug-eggnog-classic.png', '/chug-eggnog-spiced.png', '/chug-eggnog-nutmeg.png']
const currentBottle = computed(() => bottleImages[bottles.value % bottleImages.length])

function stop() {
  cancelAnimationFrame(frame)
}

function save() {
  return run(async () => { result.value = await api<Award>('attempts', { slug: 'eggnog', score: rawScore.value }) })
}

function finish() {
  stop()
  mode.value = 'done'
  seconds.value = 0
  if (rawScore.value > 0) void save()
}

function tick(now: number) {
  seconds.value = Math.max(0, Math.ceil(duration - (now - started) / 1000))
  if (seconds.value <= 0) {
    finish()
    return
  }
  frame = requestAnimationFrame(tick)
}

function start() {
  stop()
  taps.value = 0
  bottles.value = 0
  bottleTaps.value = 0
  gulp.value = 0
  seconds.value = duration
  result.value = undefined
  error.value = ''
  lastTap = 0
  started = performance.now()
  mode.value = 'playing'
  frame = requestAnimationFrame(tick)
}

function tap(event: PointerEvent) {
  if (mode.value !== 'playing') return
  event.preventDefault()
  const now = performance.now()
  if (now - lastTap < 55) return
  lastTap = now
  taps.value++
  bottleTaps.value++
  gulp.value = taps.value
  if (bottleTaps.value >= tapsPerBottle) {
    bottles.value++
    bottleTaps.value = 0
  }
}

onBeforeUnmount(stop)
</script>

<template>
  <GameStation game="eggnog" title="Jack’s Chug Challenge"
    description="Tap Jack the elf as fast as you can for 15 seconds. Every 12 taps empties a bottle."
    :idle="mode === 'idle'" :done="mode === 'done'" :busy="busy" :error="error" :award="result"
    :verdict="verdict" :score="bottles" score-label="bottles emptied" @start="start" @retry="save">

    <div v-if="mode !== 'done'" class="eggnog-stage" aria-live="polite">
      <div class="eggnog-stats">
        <span><strong>{{ seconds }}</strong> sec</span>
        <span><strong>{{ bottles }}</strong> bottles</span>
        <span><strong>{{ taps }}</strong> taps</span>
      </div>

      <button
        class="eggnog-tap"
        :class="{ gulping: gulp > 0 }"
        type="button"
        :disabled="mode !== 'playing'"
        aria-label="Tap to drink eggnog"
        @pointerdown="tap"
        @touchstart.prevent
        @dblclick.prevent
        @contextmenu.prevent
      >
        <span class="drinker" :key="gulp" aria-hidden="true">
          <img class="jack-elf" src="/jack-elf.png" alt="" draggable="false" />
          <span class="current-bottle">
            <img class="bottle-ghost" :src="currentBottle" alt="" draggable="false" />
            <img class="bottle-fill" :src="currentBottle" alt="" draggable="false" :style="{ clipPath: `inset(${bottlePercent}% 0 0 0)` }" />
          </span>
        </span>
        <span class="eggnog-call">{{ mode === 'playing' ? 'Tap! Tap! Tap!' : 'Ready?' }}</span>
      </button>

      <div class="bottle-stack" aria-label="Empty bottles">
        <img v-for="bottle in stack" :key="bottle" class="empty-bottle" :src="bottleImages[bottle % bottleImages.length]" alt="" aria-hidden="true" draggable="false" />
        <p v-if="!stack.length">Empty bottles will stack here.</p>
      </div>
    </div>

    <template #details>
      <p>{{ taps }} taps · Score {{ rawScore }}/100</p>
    </template>
  </GameStation>
</template>
