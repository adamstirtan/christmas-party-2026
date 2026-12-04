<script setup lang="ts">
import { ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, player, setPlayer, useAction, type Player } from './api'

const name = ref('')
const route = useRoute()
const router = useRouter()
const { busy, error, run } = useAction()
function next() {
  const target = route.query.next
  return typeof target === 'string' && /^\/(?:station\/[^/\\?#]+|selfie|cookie|eggnog|trivia)(?:\?|$)/.test(target) ? target : '/stations'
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
    <p class="eyebrow">The holiday house hunt</p>
    <h1>Christmas<br>Scavenger Circuit</h1>
    <p>Follow the QR codes, play five festive challenges, and watch your points light up the scoreboard.</p>
    <div v-if="player" class="stack">
      <RouterLink class="button" :to="next()">Continue as {{ player.name }}</RouterLink>
      <button class="secondary" @click="setPlayer(null)">Use a different name</button>
    </div>
    <form v-else class="stack" @submit.prevent="join">
      <label for="name">What's your name?</label>
      <input id="name" v-model="name" required maxlength="40" autocomplete="given-name" placeholder="Your name">
      <button :disabled="busy || !name.trim()">{{ busy ? 'Joining…' : 'Join the hunt' }}</button>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
    </form>
  </section>
</template>
