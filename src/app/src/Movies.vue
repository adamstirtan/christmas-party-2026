<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import { CandyCane, Film, Minus, Plus, Trophy } from '@lucide/vue'
import { api, message, updatePlayerCandyCanes, type MovieVoteState } from './api'

const state = ref<MovieVoteState>()
const error = ref('')
const saving = ref(false)
let saveQueued = false
let active = true

const standings = computed(() => [...(state.value?.movies ?? [])]
  .sort((a, b) => b.canes - a.canes || a.title.localeCompare(b.title)))
const remaining = computed(() => state.value ? state.value.allowance - state.value.spent : 0)

// Placeholder poster colours until Adam supplies box art. Art will live at
// /movies/<slug>.jpg in public/ and replace the title card below.
const posterHues: Record<string, number> = {
  'muppet-christmas-carol': 150, scrooged: 210, 'a-christmas-story': 35,
  rudolph: 0, elf: 110, 'home-alone': 45, 'christmas-vacation': 80,
  'its-a-wonderful-life': 220, 'the-grinch': 130, 'die-hard': 255,
}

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
  void save()
}

void load()
const pollTimer = window.setInterval(load, 5000)
onBeforeUnmount(() => { active = false; clearInterval(pollTimer) })
</script>

<template>
  <section class="movies stack" aria-labelledby="movies-title">
    <header class="movies-header">
      <p class="eyebrow">Candy cane cinema</p>
      <h1 id="movies-title">Christmas Movie Vote</h1>
      <p>
        Give your candy canes to your favourite Christmas movies. You start with
        3, and every Video Armageddon play earns you one more. Split them up or
        put them all on one movie, and change your mind any time.
      </p>
      <p v-if="state" class="movies-wallet" role="status">
        <CandyCane aria-hidden="true" :size="20" />
        <strong>{{ remaining }} of {{ state.allowance }} candy canes left</strong>
        <span v-if="state.bonusCanes">({{ state.bonusCanes }} earned from Video Armageddon)</span>
      </p>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <p v-else-if="!state">Loading the movies…</p>
    </header>

    <div v-if="state" class="movies-grid">
      <article v-for="movie in state.movies" :key="movie.slug" class="movie-card" :class="{ 'movie-card--voted': movie.myCanes > 0 }">
        <div class="movie-poster" :style="{ '--poster-hue': posterHues[movie.slug] ?? 150 }" aria-hidden="true">
          <Film :size="34" :stroke-width="1.5" />
          <strong>{{ movie.title }}</strong>
          <span>{{ movie.year }}</span>
        </div>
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
.movies-wallet { display: flex; flex-wrap: wrap; align-items: center; gap: .45rem; color: #ffd681; }
.movies-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: .85rem; }
@media (min-width: 760px) { .movies-grid { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
.movie-card {
  display: grid; gap: .65rem; padding: .8rem; border-radius: 1rem;
  background: var(--glass-bg); border: 1px solid var(--glass-border); box-shadow: var(--glass-shadow);
}
.movie-card--voted { border-color: #ffd681; box-shadow: 0 0 1.2rem rgb(255 214 129 / .35), var(--glass-shadow); }
.movie-poster {
  aspect-ratio: 2 / 3; display: grid; place-items: center; align-content: center; gap: .5rem;
  padding: .8rem; text-align: center; border-radius: .65rem; color: #fff7df;
  background:
    radial-gradient(circle at 50% 18%, hsl(var(--poster-hue) 80% 72% / .55), transparent 55%),
    linear-gradient(165deg, hsl(var(--poster-hue) 55% 34%), hsl(var(--poster-hue) 65% 16%));
  border: 1px solid rgb(255 247 223 / .25);
}
.movie-poster strong { font-family: Georgia, serif; font-size: clamp(1rem, 3.4vw, 1.35rem); line-height: 1.15; text-wrap: balance; }
.movie-poster span { color: #ffd681; font-weight: 750; letter-spacing: .14em; }
.movie-meta h2 { font-size: 1.05rem; }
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
