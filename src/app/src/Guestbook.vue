<script setup lang="ts">
import { ref } from 'vue'
import { api, message, player, useAction, type GuestbookEntry } from './api'

const name = ref(player.value?.name ?? '')
const text = ref('')
const image = ref('')
const entries = ref<GuestbookEntry[]>([])
const status = ref('')
const { busy, error, run } = useAction()

function load() {
  return run(async () => { entries.value = await api<GuestbookEntry[]>('guestbook') })
}

async function select(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (!file) return
  image.value = ''
  error.value = ''
  busy.value = true
  try {
    const bitmap = await createImageBitmap(file)
    try {
      const canvas = document.createElement('canvas')
      const context = canvas.getContext('2d')
      if (!context) throw new Error('Photo compression is not available on this device.')
      for (const size of [960, 720, 480, 320]) {
        const ratio = Math.min(1, size / Math.max(bitmap.width, bitmap.height))
        canvas.width = Math.max(1, Math.round(bitmap.width * ratio))
        canvas.height = Math.max(1, Math.round(bitmap.height * ratio))
        context.fillStyle = '#fff'
        context.fillRect(0, 0, canvas.width, canvas.height)
        context.drawImage(bitmap, 0, 0, canvas.width, canvas.height)
        for (const quality of [0.8, 0.6, 0.4]) {
          const candidate = canvas.toDataURL('image/jpeg', quality)
          if (candidate.length <= 100_000) { image.value = candidate; return }
        }
      }
      throw new Error('This photo could not be compressed. Choose a smaller image.')
    } finally { bitmap.close() }
  } catch (cause) { error.value = message(cause) }
  finally { busy.value = false }
}

function submit() {
  return run(async () => {
    await api('guestbook', { name: name.value, message: text.value, image: image.value })
    text.value = ''
    image.value = ''
    status.value = 'Thanks for signing the guestbook!'
    entries.value = await api<GuestbookEntry[]>('guestbook')
  })
}

function when(value: string) {
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleString([], { month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' })
}

void load()
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Party guestbook</p>
    <h1>Guestbook</h1>
    <form class="stack" @submit.prevent="submit">
      <label>Your name <input v-model="name" maxlength="40" required autocomplete="name"></label>
      <label>Message <textarea v-model="text" maxlength="500" rows="4" required placeholder="Leave a little Christmas note…"></textarea></label>
      <label>Add a photo (optional) <input type="file" accept="image/*" capture="environment" :disabled="busy" @change="select"></label>
      <label>Or choose an image <input type="file" accept="image/*" :disabled="busy" @change="select"></label>
      <img v-if="image" :src="image" alt="Your guestbook photo preview" class="photo">
      <button :disabled="busy || !name.trim() || !text.trim()">Sign guestbook</button>
    </form>
    <p v-if="status" role="status">{{ status }}</p>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
  </section>

  <section class="stack guestbook-list" aria-label="Guestbook signings">
    <h2>Signings</h2>
    <p v-if="busy && !entries.length">Loading signings…</p>
    <p v-else-if="!entries.length">No signings yet. Be the first.</p>
    <article v-for="entry in entries" :key="entry.id" class="card guestbook-entry">
      <img v-if="entry.image" :src="entry.image" :alt="`Photo from ${entry.name}`" class="photo">
      <p class="guestbook-message">{{ entry.message }}</p>
      <p class="guestbook-meta"><strong>{{ entry.name }}</strong><span v-if="when(entry.createdAt)"> · {{ when(entry.createdAt) }}</span></p>
    </article>
  </section>
</template>
