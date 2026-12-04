<script setup lang="ts">
import { ArrowLeft, Snowflake } from '@lucide/vue'
import { player } from './api'
import { partyName } from './party'

const snow = Array.from({ length: 18 }, (_, index) => ({
  left: `${(index * 37 + 5) % 100}%`,
  width: `${2 + index % 4}px`,
  animationDelay: `${-index * 1.37}s`,
  animationDuration: `${12 + index % 7 * 2}s`,
}))
</script>

<template>
  <div v-if="$route.path !== '/print-qr'" class="snow" aria-hidden="true">
    <i v-for="(flake, index) in snow" :key="index" :style="flake"></i>
  </div>
  <header v-if="$route.path !== '/display'" class="party-header">
    <div class="nav">
      <RouterLink to="/" class="brand"><Snowflake aria-hidden="true" :size="20" :stroke-width="2" /> {{ partyName }}</RouterLink>
      <nav aria-label="Party navigation">
        <RouterLink to="/stations" :class="{ 'nav-current': $route.meta.player || $route.path.startsWith('/station/') }">Games</RouterLink>
        <RouterLink to="/display">Scoreboard</RouterLink>
        <RouterLink to="/guestbook">Guestbook</RouterLink>
      </nav>
    </div>
  </header>
  <main :class="$route.path === '/display' ? 'projector' : 'page'">
    <RouterLink v-if="$route.meta.player || $route.path.startsWith('/station/')" class="back-link" to="/stations"><ArrowLeft aria-hidden="true" :size="18" :stroke-width="2" /> All games</RouterLink>
    <section v-if="$route.meta.player && !player" class="card stack">
      <h1>Join the party to play</h1>
      <p>Enter your name and we'll bring you right back to this game.</p>
      <RouterLink class="button" :to="{ path: '/', query: { next: $route.fullPath } }">Join the party</RouterLink>
    </section>
    <RouterView v-else :key="$route.path" />
  </main>
</template>
