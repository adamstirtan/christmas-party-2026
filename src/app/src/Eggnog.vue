<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import { Play, RotateCcw } from '@lucide/vue'
import { api, useAction, type Award } from './api'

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
  <section class="card stack">
    <p class="eyebrow">Station · Tap challenge</p>
    <h1>Jack’s Chug Challenge</h1>
    <p>Tap Jack the elf as fast as you can for 15 seconds. Every 12 taps empties a bottle.</p>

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

      <progress :value="bottlePercent" max="100" aria-label="Current bottle"></progress>
      <p>Current bottle: {{ bottlePercent }}% empty</p>
    </div>

    <div v-if="mode === 'done'" class="cookie-result stack" role="status">
      <h2>{{ verdict }}</h2>
      <p><strong>{{ bottles }}</strong> bottles emptied</p>
      <p>{{ taps }} taps · Score {{ rawScore }}/100</p>
      <p v-if="busy">Saving your score…</p>
      <p v-else-if="result">{{ `+${result.added} points! Personal best: ${result.score}/100.` }}</p>
    </div>

    <p v-if="error" role="alert" class="error">{{ error }}</p>
    <div class="actions">
      <button v-if="mode === 'idle' || mode === 'done'" :disabled="busy" @click="start"><Play aria-hidden="true" :size="20" :stroke-width="2" /> {{ mode === 'done' ? 'Play again' : 'Start chugging' }}</button>
      <button v-if="mode === 'done' && error" class="secondary" :disabled="busy" @click="save"><RotateCcw aria-hidden="true" :size="20" :stroke-width="2" /> Retry saving score</button>
    </div>
  </section>
</template>
