<script setup lang="ts">
import { player } from './api'
</script>

<template>
  <header v-if="$route.path !== '/display'" class="nav">
    <RouterLink to="/" class="brand"><span aria-hidden="true">✦</span> Christmas Circuit</RouterLink>
    <nav aria-label="Main"><RouterLink to="/stations">Stations</RouterLink> <RouterLink to="/display">Scoreboard</RouterLink></nav>
  </header>
  <main :class="$route.path === '/display' ? 'projector' : 'page'">
    <section v-if="$route.meta.player && !player" class="card">
      <h1>Join the hunt first</h1>
      <p>Enter your name and we'll bring you right back here.</p>
      <RouterLink class="button" :to="{ path: '/', query: { next: $route.fullPath } }">Join the hunt</RouterLink>
    </section>
    <RouterView v-else :key="$route.path" />
  </main>
</template>
