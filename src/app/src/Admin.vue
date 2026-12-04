<script setup lang="ts">
import { onBeforeUnmount, ref } from 'vue'
import { api, request, useAction, type Photo, type Station } from './api'

const pin = ref('')
const unlocked = ref(false)
const photos = ref<(Photo & { preview: string })[]>([])
const stations = ref<Station[]>([])
const players = ref<{ id: string; name: string }[]>([])
const playerId = ref('')
const points = ref<number>()
const confirm = ref('')
const status = ref('')
const { busy, error, run } = useAction()
let active = true

function release() { for (const photo of photos.value) URL.revokeObjectURL(photo.preview); photos.value = [] }

async function refresh() {
  const [pending, available, guests] = await Promise.all([
    api<Photo[]>('manage/photos', undefined, pin.value), api<Station[]>('stations'),
    api<{ id: string; name: string }[]>('manage/players', undefined, pin.value),
  ])
  const loaded: typeof photos.value = []
  try {
    for (const photo of pending) {
      if (!active) break
      const response = await request(photo.image.slice('/api/'.length), undefined, pin.value)
      loaded.push({ ...photo, preview: URL.createObjectURL(await response.blob()) })
    }
  } catch (cause) { for (const photo of loaded) URL.revokeObjectURL(photo.preview); throw cause }
  if (!active) { for (const photo of loaded) URL.revokeObjectURL(photo.preview); return }
  release()
  photos.value = loaded
  stations.value = available
  players.value = guests
  if (!guests.some(guest => guest.id === playerId.value)) playerId.value = ''
  unlocked.value = true
}

function moderate(id: string, action: 'approve' | 'reject') {
  return run(async () => {
    await api(`manage/photos/${encodeURIComponent(id)}/${action}`, {}, pin.value)
    status.value = action === 'approve' ? 'Photo approved.' : 'Photo rejected.'
    await refresh()
  })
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

onBeforeUnmount(() => { active = false; release() })
</script>

<template>
  <p class="eyebrow">Host controls</p><h1>Party admin</h1>
  <p v-if="error" class="error" role="alert">{{ error }}</p>
  <p v-if="status" role="status">{{ status }}</p>
  <form v-if="!unlocked" class="card stack" @submit.prevent="run(refresh)">
    <label for="pin">Admin PIN</label><input id="pin" v-model="pin" type="password" maxlength="128" required><button :disabled="busy">Unlock</button>
  </form>
  <div v-else class="stack">
    <div class="actions"><button class="secondary" :disabled="busy" @click="run(refresh)">Refresh</button><RouterLink to="/print-qr">Print QR codes</RouterLink></div>
    <section class="card stack">
      <h2>Pending photos</h2><p v-if="!photos.length">No photos waiting for approval.</p>
      <article v-for="photo in photos" :key="photo.id" class="stack"><img class="photo" :src="photo.preview" :alt="`Photo submitted by ${photo.name}`"><strong>{{ photo.name }}</strong><div class="actions"><button :disabled="busy" @click="moderate(photo.id, 'approve')">Approve</button><button class="secondary" :disabled="busy" @click="moderate(photo.id, 'reject')">Reject</button></div></article>
    </section>
    <section class="card stack"><h2>Stations</h2><div v-for="station in stations" :key="station.slug" class="row"><span>{{ station.name }}</span><button class="secondary" :disabled="busy" @click="toggle(station)">{{ station.active ? 'Close' : 'Open' }}</button></div></section>
    <form class="card stack" @submit.prevent="adjust">
      <h2>Adjust points</h2><label>Guest <select v-model="playerId" required><option value="" disabled>Select a guest</option><option v-for="guest in players" :key="guest.id" :value="guest.id">{{ guest.name }}</option></select></label>
      <label>Points (positive or negative) <input v-model.number="points" type="number" min="-999" max="999" required></label><button :disabled="busy || !points">Apply adjustment</button>
    </form>
    <form class="card stack" @submit.prevent="reset">
      <h2>Reset party</h2><p>This permanently clears guests, points, attempts, and photos. Station and quiz settings are kept.</p><label>Type RESET to confirm <input v-model="confirm" autocomplete="off"></label><button class="danger" :disabled="busy || confirm !== 'RESET'">Reset party data</button>
    </form>
  </div>
</template>
