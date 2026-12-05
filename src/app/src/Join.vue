<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ArrowRight, Pencil, ScanLine, Snowflake, UserRound } from '@lucide/vue'
import { api, player, setPlayer, useAction, type Player } from './api'
import { partyName } from './party'

const name = ref('')
const switchingName = ref(false)
const nameInput = ref<HTMLInputElement>()
const switchButton = ref<HTMLButtonElement>()
const route = useRoute()
const router = useRouter()
const { busy, error, run } = useAction()
const destination = computed(() => {
  const target = route.query.next
  return typeof target === 'string' && /^\/(?:station\/[^/\\?#]+|cookie|eggnog|ornament|launch|rooftop|nes|snowball)(?:\?|$)/.test(target) ? target : '/stations'
})
const heading = computed(() => player.value && switchingName.value ? 'Use a different name' : player.value ? 'Ready to play?' : 'Join the party')

async function startSwitch() {
  name.value = ''
  switchingName.value = true
  await nextTick()
  nameInput.value?.focus()
}

async function cancelSwitch() {
  name.value = ''
  error.value = ''
  switchingName.value = false
  await nextTick()
  switchButton.value?.focus()
}

function join() {
  return run(async () => {
    setPlayer(await api<Player>('players', { name: name.value.trim() }))
    switchingName.value = false
    await router.replace(destination.value)
  })
}
</script>

<template>
  <section class="card welcome" aria-labelledby="party-title">
    <div class="welcome-intro">
      <div class="welcome-kicker">
        <span class="welcome-emblem"><Snowflake aria-hidden="true" :size="26" :stroke-width="1.5" /></span>
        <span class="eyebrow">The Christmas game night</span>
      </div>
      <h1 id="party-title">{{ partyName }}</h1>
      <p>Play in any order, earn points, and see who tops the scoreboard.</p>
    </div>

    <section class="welcome-panel" aria-labelledby="welcome-heading">
      <h2 id="welcome-heading">{{ heading }}</h2>
      <template v-if="player && !switchingName">
        <div class="welcome-player">
          <span class="welcome-avatar"><UserRound aria-hidden="true" :size="20" /></span>
          <p>Playing as <strong>{{ player.name }}</strong></p>
        </div>
        <RouterLink class="button welcome-primary" :to="destination">
          {{ destination === '/stations' ? 'Explore games' : 'Continue to game' }}
          <ArrowRight aria-hidden="true" :size="20" />
        </RouterLink>
        <button ref="switchButton" class="welcome-quiet" type="button" @click="startSwitch">
          <Pencil aria-hidden="true" :size="16" /> Use a different name
        </button>
      </template>
      <form v-else class="welcome-form" :class="{ 'welcome-form--join': !player }" @submit.prevent="join">
        <p v-if="player">This starts a new player session. Points from this session won't move to the new name.</p>
        <input id="name" ref="nameInput" v-model="name" required maxlength="40" autocomplete="given-name" aria-label="First name or nickname" placeholder="First name or nickname" :readonly="busy">
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <button class="welcome-primary" :disabled="busy || !name.trim()">
          {{ busy ? 'Joining…' : destination === '/stations' ? 'Join & explore games' : 'Join & continue to game' }}
          <ArrowRight aria-hidden="true" :size="20" />
        </button>
        <button v-if="player" class="welcome-quiet" type="button" :disabled="busy" @click="cancelSwitch">Cancel</button>
      </form>
    </section>

    <p class="welcome-tip"><ScanLine aria-hidden="true" :size="20" /> <span>Found a QR code? Scan it to unlock points!</span></p>
  </section>
</template>

<style scoped>
.welcome {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  align-items: center;
  gap: clamp(1.25rem, 4vw, 2.25rem);
  padding: clamp(1rem, 4vw, 2.5rem);
  border-radius: 1.75rem;
  background: radial-gradient(ellipse at top left, rgb(255 214 129 / .13), transparent 58%), var(--glass-bg);
}
.welcome-intro { display: grid; gap: .95rem; }
.welcome-intro h1 { max-width: 12ch; font-size: clamp(2rem, 5.6vw, 4rem); letter-spacing: -.035em; text-wrap: balance; }
.welcome-intro p { max-width: 32ch; text-wrap: pretty; }
.welcome-kicker, .welcome-player, .welcome-tip { display: flex; align-items: center; gap: .7rem; }
.welcome-emblem, .welcome-avatar {
  display: grid;
  flex: none;
  place-items: center;
  border-radius: 50%;
  color: var(--gold);
  background: rgb(255 214 129 / .11);
}
.welcome-emblem { width: 2.75rem; height: 2.75rem; border: 1px solid rgb(255 214 129 / .35); }
.welcome-avatar { width: 2.5rem; height: 2.5rem; }
.welcome-panel {
  display: grid;
  gap: .8rem;
  min-width: 0;
  padding: clamp(1rem, 3vw, 1.5rem);
  border: 1px solid var(--glass-border);
  border-radius: 1.25rem;
  background: rgb(16 41 31 / .82);
  box-shadow: 0 .65rem 1.8rem rgb(0 0 0 / .15);
}
.welcome-panel h2 { font-family: inherit; font-size: clamp(1.25rem, 3vw, 1.45rem); letter-spacing: -.025em; }
.welcome-form { display: grid; gap: .75rem; }
.welcome-form--join { margin-top: .5rem; }
.welcome-form input { min-height: 48px; border-radius: .75rem; background: rgb(255 247 223 / .07); }
.welcome-form input::placeholder { color: var(--muted); opacity: .82; }
.welcome-form input:placeholder-shown:not(:focus, :active, :read-only) {
  border-color: rgb(255 214 129 / .6);
  box-shadow: 0 0 .5rem rgb(255 214 129 / .15);
}
@media (prefers-reduced-motion: no-preference) {
  .welcome-form input:placeholder-shown:not(:focus, :active, :read-only) { animation: welcome-name-glow 2.4s ease-in-out 2; }
}
@keyframes welcome-name-glow {
  50% { border-color: var(--gold); box-shadow: 0 0 .85rem rgb(255 214 129 / .45); }
}
.welcome-player p { min-width: 0; font-size: .85rem; }
.welcome-player strong { display: block; color: #fff7df; font-size: 1rem; overflow-wrap: anywhere; }
.welcome-primary { min-height: 48px; padding-inline: .6rem; border-radius: .8rem; background: linear-gradient(#ffe5aa, var(--gold)); text-align: center; line-height: 1.25; }
.welcome-primary:not(:disabled):hover { background: #ffe5aa; }
.welcome-quiet { justify-self: center; padding: .35rem .6rem; border-radius: .75rem; background: transparent; color: var(--gold); font-size: .9rem; }
.welcome-quiet:hover { background: rgb(255 247 223 / .08); }
.welcome-quiet svg { width: 1rem; height: 1rem; }
.welcome-tip { grid-column: 1 / -1; align-items: flex-start; padding-top: .9rem; border-top: 1px solid var(--glass-border); font-size: .9rem; }
.welcome-tip svg { flex: none; color: var(--gold); margin-top: .1rem; }

@media (max-width: 680px) {
  .welcome { grid-template-columns: minmax(0, 1fr); }
  .welcome-intro { gap: .65rem; }
  .welcome-intro h1 { max-width: none; text-wrap: wrap; }
}
</style>
