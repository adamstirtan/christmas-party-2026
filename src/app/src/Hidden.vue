<script setup lang="ts">
import { ref } from 'vue'
import { useRoute } from 'vue-router'
import { Gift, PartyPopper, RotateCcw, Snowflake, Sparkles, TreePine } from '@lucide/vue'
import { api, player, useAction, type Award } from './api'

const route = useRoute()
const result = ref<Award>()
const { busy, error, run } = useAction()

function claim() {
  const slug = route.params.slug
  const token = route.query.token
  if (typeof slug !== 'string' || typeof token !== 'string' || !token) return
  return run(async () => { result.value = await api<Award>('attempts', { slug, token }) })
}
void claim()
</script>

<template>
  <section class="hidden-splash" aria-labelledby="hidden-title">
    <div class="hidden-splash-lights" aria-hidden="true"><span v-for="n in 18" :key="n" :style="`--i:${n}`"></span></div>
    <TreePine class="hidden-splash-tree hidden-splash-tree--left" aria-hidden="true" :size="72" :stroke-width="1.4" />
    <TreePine class="hidden-splash-tree hidden-splash-tree--right" aria-hidden="true" :size="72" :stroke-width="1.4" />
    <p class="hidden-splash-kicker"><Snowflake aria-hidden="true" :size="18" /> Secret Santa bonus <Snowflake aria-hidden="true" :size="18" /></p>
    <h1 id="hidden-title">You found it!</h1>
    <p v-if="busy" class="hidden-splash-status" role="status">Checking your find…</p>
    <template v-else-if="result">
      <p class="hidden-splash-points" role="status">
        <PartyPopper aria-hidden="true" :size="28" />
        {{ result.unchanged ? 'You already collected these points.' : `+${result.added} points, ${player?.name}!` }}
      </p>
      <p class="hidden-splash-sub">{{ result.unchanged ? 'This code only pays out once. Five more are hiding around the house.' : 'Nice hunting. Five more codes are hiding around the house.' }}</p>
    </template>
    <template v-else-if="error">
      <p class="hidden-splash-status" role="alert">{{ error }}</p>
      <button type="button" :disabled="busy" @click="claim"><RotateCcw aria-hidden="true" :size="20" :stroke-width="2" /> Try again</button>
    </template>
    <p v-else class="hidden-splash-status">This code is missing its secret token. Scan the printed QR code again.</p>
    <div class="hidden-splash-actions">
      <RouterLink class="button" to="/stations"><Sparkles aria-hidden="true" :size="20" :stroke-width="2" /> Play the games</RouterLink>
      <RouterLink class="button secondary" to="/display"><Gift aria-hidden="true" :size="20" :stroke-width="2" /> Scoreboard</RouterLink>
    </div>
  </section>
</template>
