<script setup lang="ts">
import { ref } from 'vue'
import { DoorClosed, DoorOpen, LockOpen, Printer, RefreshCw, SlidersHorizontal, Trash2 } from '@lucide/vue'
import { api, useAction, type Station } from './api'

const pin = ref('')
const unlocked = ref(false)
const stations = ref<Station[]>([])
const players = ref<{ id: string; name: string }[]>([])
const playerId = ref('')
const points = ref<number>()
const confirm = ref('')
const status = ref('')
const { busy, error, run } = useAction()
async function refresh() {
  const [available, guests] = await Promise.all([
    api<Station[]>('stations'),
    api<{ id: string; name: string }[]>('manage/players', undefined, pin.value),
  ])
  stations.value = available.filter(station => station.type !== 'selfie' && station.slug !== 'selfie')
  players.value = guests
  if (!guests.some(guest => guest.id === playerId.value)) playerId.value = ''
  unlocked.value = true
}

function toggle(station: Station) {
  return run(async () => {
    const { active } = await api<{ active: boolean }>(`manage/stations/${encodeURIComponent(station.slug)}`, { active: !station.active }, pin.value, 'PATCH')
    station.active = active
    status.value = `${station.name} ${active ? 'opened' : 'closed'}.`
  })
}

function adjust() {
  return run(async () => {
    await api('manage/points', { playerId: playerId.value, points: points.value }, pin.value)
    points.value = undefined
    status.value = 'Points adjusted.'
  })
}

function reset() {
  return run(async () => {
    await api('manage/reset', { confirm: confirm.value }, pin.value)
    confirm.value = ''
    status.value = 'Party data cleared.'
    await refresh()
  })
}

</script>

<template>
  <p class="eyebrow">Host controls</p><h1>Party admin</h1>
  <p v-if="error" class="error" role="alert">{{ error }}</p>
  <p v-if="status" role="status">{{ status }}</p>
  <form v-if="!unlocked" class="card stack" @submit.prevent="run(refresh)">
    <label for="pin">Admin PIN</label><input id="pin" v-model="pin" type="password" maxlength="128" required><button :disabled="busy"><LockOpen aria-hidden="true" :size="20" :stroke-width="2" /> Unlock</button>
  </form>
  <div v-else class="stack">
    <div class="actions"><button class="secondary" :disabled="busy" @click="run(refresh)"><RefreshCw aria-hidden="true" :size="20" :stroke-width="2" /> Refresh</button><RouterLink to="/print-qr"><Printer aria-hidden="true" :size="20" :stroke-width="2" /> Print QR codes</RouterLink></div>
    <section class="card stack"><h2>Stations</h2><div v-for="station in stations" :key="station.slug" class="row"><span>{{ station.name }}</span><button class="secondary" :disabled="busy" @click="toggle(station)"><component :is="station.active ? DoorClosed : DoorOpen" aria-hidden="true" :size="20" :stroke-width="2" />{{ station.active ? 'Close' : 'Open' }}</button></div></section>
    <form class="card stack" @submit.prevent="adjust">
      <h2>Adjust points</h2><label>Guest <select v-model="playerId" required><option value="" disabled>Select a guest</option><option v-for="guest in players" :key="guest.id" :value="guest.id">{{ guest.name }}</option></select></label>
      <label>Points (positive or negative) <input v-model.number="points" type="number" min="-999" max="999" required></label><button :disabled="busy || !points"><SlidersHorizontal aria-hidden="true" :size="20" :stroke-width="2" /> Apply adjustment</button>
    </form>
    <form class="card stack" @submit.prevent="reset">
      <h2>Reset party</h2><p>This permanently clears guests, points, attempts, and guestbook signings. Station settings are kept.</p><label>Type RESET to confirm <input v-model="confirm" autocomplete="off"></label><button class="danger" :disabled="busy || confirm !== 'RESET'"><Trash2 aria-hidden="true" :size="20" :stroke-width="2" /> Reset party data</button>
    </form>
  </div>
</template>
