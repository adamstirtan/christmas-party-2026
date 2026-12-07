<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ArrowRight, LogOut, UserRound } from '@lucide/vue'
import { api, ApiRequestError, player, setPlayer, useAction, type Player } from './api'
import { partyName } from './party'

const name = ref('')
const duplicateName = ref('')
const nameInput = ref<HTMLInputElement>()
const route = useRoute()
const router = useRouter()
const { busy, error, run } = useAction()
const returnRoute = computed(() => {
  const target = route.query.next
  if (typeof target !== 'string' || !/^\/(?![/\\])/.test(target)) return
  const resolved = router.resolve(target)
  if (resolved.meta.player || resolved.meta.requiresPlayer) return resolved
})
const destination = computed(() => returnRoute.value?.fullPath ?? '/stations')
const playLabel = computed(() => {
  if (!returnRoute.value || returnRoute.value.path === '/stations') return 'Explore games'
  return returnRoute.value.meta.player || returnRoute.value.path.startsWith('/station/') ? 'Continue to game' : 'Continue'
})
async function logout() {
  setPlayer(null)
  name.value = ''
  error.value = ''
  await nextTick()
  nameInput.value?.focus()
}

async function chooseAnotherName() {
  duplicateName.value = ''
  await nextTick()
  nameInput.value?.focus()
}

function join(confirmDuplicateName = false) {
  const submittedName = name.value.trim()
  if (!submittedName || confirmDuplicateName !== (duplicateName.value === submittedName)) return
  return run(async () => {
    const previousPlayer = player.value
    let joinedPlayer: Player
    try {
      joinedPlayer = await api<Player>('players', { name: submittedName, confirmDuplicateName })
    } catch (cause) {
      if (confirmDuplicateName || !(cause instanceof ApiRequestError) || cause.status !== 409) throw cause
      duplicateName.value = submittedName
      return
    }
    // Do not restore a session if the guest logged out while joining.
    if (player.value !== previousPlayer) return
    setPlayer(joinedPlayer)
    await router.replace(destination.value)
  })
}
</script>

<template>
  <section class="card welcome" aria-labelledby="party-title">
    <header class="welcome-masthead">
      <svg class="welcome-ornaments" viewBox="0 0 320 76" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="1.25" stroke-linecap="round" stroke-linejoin="round">
        <g class="welcome-ornament-art">
          <g opacity=".56">
            <path d="M112 0v18m-4 0h8v5h-8zM212 0v27m-3 0h6v4h-6z" />
            <circle cx="112" cy="34" r="11" />
            <circle cx="212" cy="39" r="8" />
            <path d="M102 33q10 6 20 0m83 5q7 4 14 0" />
          </g>
          <g fill="currentColor" stroke="none" opacity=".7">
            <path d="M76 27q0 6 6 6-6 0-6 6 0-6-6-6 6 0 6-6Zm169 21q0 5 5 5-5 0-5 5 0-5-5-5 5 0 5-5ZM134 55q0 4 4 4-4 0-4 4 0-4-4-4 4 0 4-4Z" />
            <circle cx="88" cy="53" r="1.2" />
            <circle cx="236" cy="24" r="1.2" />
            <circle cx="192" cy="58" r="1.2" />
          </g>
          <path d="M160 0v11m-6 0h12v6h-12z" />
          <circle cx="160" cy="38" r="21" fill="currentColor" fill-opacity=".08" />
          <path d="M140 31q20 13 40 0m-40 14q20 13 40 0M160 28q0 10 10 10-10 0-10 10 0-10-10-10 10 0 10-10Z" />
        </g>
      </svg>
      <h1 id="party-title" class="welcome-title">{{ partyName }}</h1>
    </header>

    <section class="welcome-panel" :aria-labelledby="player ? undefined : 'welcome-heading'" :aria-label="player ? 'Player actions' : undefined">
      <h2 v-if="!player" id="welcome-heading">Join the party</h2>
      <template v-if="player">
        <div class="welcome-player">
          <span class="welcome-avatar"><UserRound aria-hidden="true" :size="20" /></span>
          <p>Playing as <strong>{{ player.name }}</strong></p>
        </div>
        <RouterLink class="button welcome-primary" :to="destination">
          {{ playLabel }}
          <ArrowRight aria-hidden="true" :size="20" />
        </RouterLink>
        <button class="welcome-quiet" type="button" @click="logout">
          <LogOut aria-hidden="true" :size="16" /> Log out
        </button>
      </template>
      <form v-else class="welcome-form welcome-form--join" @submit.prevent="join()">
        <input id="name" ref="nameInput" v-model="name" required maxlength="40" autocomplete="given-name" aria-label="First name or nickname" placeholder="First name or nickname" :readonly="busy" @input="duplicateName = ''; error = ''">
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <template v-if="duplicateName">
          <p role="status">Someone is already playing as {{ duplicateName }}. If you continue, you'll share their leaderboard entry.</p>
          <button class="welcome-primary" type="button" :disabled="busy" @click="join(true)">{{ busy ? 'Joining…' : 'Continue with this name' }}</button>
          <button class="welcome-quiet" type="button" :disabled="busy" @click="chooseAnotherName">Choose another name</button>
        </template>
        <button v-else class="welcome-primary" :disabled="busy || !name.trim()">
          {{ busy ? 'Joining…' : `Join & ${playLabel.toLowerCase()}` }}
          <ArrowRight aria-hidden="true" :size="20" />
        </button>
      </form>
    </section>

  </section>
</template>

<style scoped>
.welcome {
  --welcome-padding: clamp(1rem, 4vw, 2.5rem);
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  align-items: center;
  gap: clamp(1.25rem, 4vw, 2.25rem);
  padding: var(--welcome-padding);
  border-radius: 1.75rem;
  background: radial-gradient(ellipse at top left, rgb(255 214 129 / .13), transparent 58%), var(--glass-bg);
}
.welcome-masthead {
  display: grid;
  align-self: start;
  justify-items: center;
  row-gap: .5rem;
  min-width: 0;
  margin-top: calc(-1 * var(--welcome-padding));
  padding: 0 0 .4rem;
  background: radial-gradient(ellipse at 50% 20%, rgb(255 214 129 / .16), transparent 68%);
}
.welcome-ornaments { display: block; width: min(100%, 19rem); height: auto; color: var(--gold); filter: drop-shadow(0 0 .5rem rgb(255 214 129 / .25)); }
.welcome-title { max-width: 12ch; font-size: clamp(2rem, 5.6vw, 4rem); letter-spacing: -.035em; text-align: center; text-wrap: balance; text-shadow: 0 .15rem 1.1rem rgb(255 214 129 / .16); }
.welcome-player { display: flex; align-items: center; gap: .7rem; }
.welcome-avatar {
  display: grid;
  flex: none;
  place-items: center;
  border-radius: 50%;
  color: var(--gold);
  background: rgb(255 214 129 / .11);
}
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

@media (max-width: 680px) {
  .welcome {
    grid-template-columns: minmax(0, 1fr);
    grid-template-rows: auto 1fr;
    gap: clamp(1.75rem, 5vh, 2.75rem);
    min-block-size: clamp(30rem, 70svh, 41rem);
    padding-bottom: 1.5rem;
  }
  .welcome-masthead { row-gap: 1.25rem; }
  .welcome-ornaments { width: min(100%, 25rem); }
  .welcome-ornament-art { transform-origin: center top; transform: scale(1.2); }
  .welcome-title { max-width: 13ch; font-size: clamp(1.85rem, 8vw, 3rem); }
  .welcome-panel { align-self: stretch; align-content: center; gap: 1.25rem; padding-block: 1.5rem; }
  .welcome-form { gap: 1rem; }
}
</style>
