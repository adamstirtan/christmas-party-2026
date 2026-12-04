<script setup lang="ts">
import { ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { Gamepad2, PartyPopper, Pencil, Play } from '@lucide/vue'
import { api, player, setPlayer, useAction, type Player } from './api'
import { partyName } from './party'

const name = ref('')
const route = useRoute()
const router = useRouter()
const { busy, error, run } = useAction()
function next() {
  const target = route.query.next
  return typeof target === 'string' && /^\/(?:station\/[^/\\?#]+|cookie|eggnog|ornament|launch|rooftop|nes)(?:\?|$)/.test(target) ? target : '/stations'
}
function join() {
  return run(async () => {
    setPlayer(await api<Player>('players', { name: name.value.trim() }))
    await router.replace(next())
  })
}
</script>

<template>
  <section class="card hero">
    <p class="eyebrow">A night of merry competition</p>
    <h1>{{ partyName }}</h1>
    <p>Pick a party game or scan a QR sign. Earn points, cheer each other on, and see who tops the scoreboard.</p>
    <div v-if="player" class="stack">
      <RouterLink class="button" :to="next()"><component :is="next() === '/stations' ? Gamepad2 : Play" aria-hidden="true" :size="20" :stroke-width="2" />{{ next() === '/stations' ? 'Explore games' : 'Continue to game' }}</RouterLink>
      <p>Playing as <strong>{{ player.name }}</strong></p>
      <button class="secondary" @click="setPlayer(null)"><Pencil aria-hidden="true" :size="20" :stroke-width="2" /> Use a different name</button>
    </div>
    <form v-else class="stack" @submit.prevent="join">
      <label for="name">What's your name?</label>
      <input id="name" v-model="name" required maxlength="40" autocomplete="given-name" placeholder="Your name">
      <button :disabled="busy || !name.trim()"><PartyPopper aria-hidden="true" :size="20" :stroke-width="2" /> {{ busy ? 'Joining…' : 'Join the party' }}</button>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
    </form>
  </section>
</template>
