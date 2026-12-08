<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import { CandyCane, Minus, Plus, Trophy } from '@lucide/vue'
import { api, message, updatePlayerCandyCanes, type MovieVoteState } from './api'

const state = ref<MovieVoteState>()
const error = ref('')
const saving = ref(false)
let saveQueued = false
let active = true

const standings = computed(() => [...(state.value?.movies ?? [])]
  .sort((a, b) => b.canes - a.canes || a.title.localeCompare(b.title)))
const remaining = computed(() => state.value ? state.value.allowance - state.value.spent : 0)

// Box art lives at /movies/<slug>.jpg in public/, normalized to 600x900.
async function load() {
  try {
    const next = await api<MovieVoteState>('movie-votes')
    if (!active || saving.value) return
    state.value = next
    updatePlayerCandyCanes(next)
    error.value = ''
  } catch (cause) {
    if (active) error.value = message(cause)
  }
}

async function save() {
  if (!state.value) return
  if (saving.value) { saveQueued = true; return }
  saving.value = true
  try {
    const allocations = Object.fromEntries(state.value.movies.map(m => [m.slug, m.myCanes]))
    state.value = await api<MovieVoteState>('movie-votes', { allocations })
    updatePlayerCandyCanes(state.value)
    error.value = ''
  } catch (cause) {
    error.value = message(cause)
    await load()
  } finally {
    saving.value = false
    if (saveQueued) { saveQueued = false; void save() }
  }
}

function adjust(slug: string, delta: number) {
  if (!state.value) return
  const movie = state.value.movies.find(m => m.slug === slug)
  if (!movie) return
  const next = movie.myCanes + delta
  if (next < 0 || (delta > 0 && remaining.value <= 0)) return
  movie.myCanes = next
  state.value.spent += delta
  updatePlayerCandyCanes({ ...state.value, remaining: remaining.value })
  void save()
}

void load()
const pollTimer = window.setInterval(load, 5000)
onBeforeUnmount(() => { active = false; clearInterval(pollTimer) })
</script>

<template>
  <section class="movies stack" aria-labelledby="movies-title">
    <header class="movies-header">
      <p class="eyebrow">Ten movies enter. One winner.</p>
      <h1 id="movies-title">Christmas Movie Showdown</h1>
      <p>
        Give your candy canes to your favourite Christmas movies. You start with
        3, and every Video Armageddon play earns you one more. Split them up or
        put them all on one movie, and change your mind any time. Your candy
        cane counter up top shows how many you have left.
      </p>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <p v-else-if="!state">Loading the movies…</p>
    </header>

    <div v-if="state" class="movies-grid">
      <article v-for="movie in state.movies" :key="movie.slug" class="movie-card" :class="{ 'movie-card--voted': movie.myCanes > 0 }">
        <img class="movie-poster" :src="`/movies/${movie.slug}.jpg`" :alt="`${movie.title} poster`" width="600" height="900" loading="lazy" />
        <div class="movie-meta">
          <h2>{{ movie.title }}</h2>
          <p>{{ movie.year }} · {{ movie.canes }} {{ movie.canes === 1 ? 'candy cane' : 'candy canes' }}</p>
        </div>
        <div class="movie-vote">
          <button type="button" :disabled="movie.myCanes === 0" :aria-label="`Take a candy cane from ${movie.title}`" @click="adjust(movie.slug, -1)">
            <Minus aria-hidden="true" :size="18" />
          </button>
          <span class="movie-my-canes" :aria-label="`You gave ${movie.title} ${movie.myCanes} candy canes`">
            <CandyCane v-for="n in movie.myCanes" :key="n" aria-hidden="true" :size="18" />
            <span v-if="!movie.myCanes">0</span>
          </span>
          <button type="button" :disabled="remaining <= 0" :aria-label="`Give a candy cane to ${movie.title}`" @click="adjust(movie.slug, 1)">
            <Plus aria-hidden="true" :size="18" />
          </button>
        </div>
      </article>
    </div>

    <section v-if="state" class="card movies-standings" aria-labelledby="movies-standings-title">
      <h2 id="movies-standings-title"><Trophy aria-hidden="true" :size="22" /> Full standings</h2>
      <ol>
        <li v-for="(movie, index) in standings" :key="movie.slug" :class="{ 'movies-standings--top': index < 3 && movie.canes > 0 }">
          <span class="movies-rank">{{ index + 1 }}</span>
          <strong>{{ movie.title }}</strong>
          <span class="movies-canes">{{ movie.canes }} <CandyCane aria-hidden="true" :size="16" /></span>
        </li>
      </ol>
    </section>
  </section>
</template>

<style scoped>
.movies { display: grid; gap: 1.25rem; }
.movies-header { display: grid; gap: .6rem; }
.movies-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); grid-auto-rows: 1fr; gap: .85rem; }
@media (min-width: 760px) { .movies-grid { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
.movie-card {
  display: grid; grid-template-rows: auto 1fr auto; gap: .65rem; padding: .8rem; border-radius: 1rem;
  background: var(--glass-bg); border: 1px solid var(--glass-border); box-shadow: var(--glass-shadow);
}
.movie-card--voted { border-color: #ffd681; box-shadow: 0 0 1.2rem rgb(255 214 129 / .35), var(--glass-shadow); }
.movie-poster {
  width: 100%; height: auto; aspect-ratio: 2 / 3; object-fit: cover; display: block;
  border-radius: .65rem; border: 1px solid rgb(255 247 223 / .25);
}
.movie-meta h2 { font-size: 1.05rem; line-height: 1.2; min-height: 2.4em; }
.movie-meta p { font-size: .85rem; }
.movie-vote { display: grid; grid-template-columns: 44px 1fr 44px; align-items: center; gap: .4rem; }
.movie-vote button { padding: 0; }
.movie-my-canes { display: flex; flex-wrap: wrap; justify-content: center; gap: .1rem; color: #ff8fab; font-weight: 800; min-height: 1.4rem; align-items: center; }
.movies-standings h2 { display: flex; align-items: center; gap: .5rem; margin-bottom: .8rem; }
.movies-standings ol { list-style: none; margin: 0; padding: 0; display: grid; gap: .35rem; }
.movies-standings li {
  display: grid; grid-template-columns: 2rem minmax(0, 1fr) auto; gap: .6rem; align-items: center;
  padding: .45rem .6rem; border-radius: .6rem; background: rgb(255 247 223 / .06);
}
.movies-standings--top { background: rgb(255 214 129 / .16); border: 1px solid rgb(255 214 129 / .45); }
.movies-rank { font-weight: 900; color: #ffd681; text-align: center; }
.movies-canes { display: inline-flex; align-items: center; gap: .3rem; font-weight: 800; color: #ff8fab; }
</style>
