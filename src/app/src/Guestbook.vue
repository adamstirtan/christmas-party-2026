<script setup lang="ts">
import { ref } from 'vue'
import { Camera, Gift, PenLine, ScrollText, Star } from '@lucide/vue'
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
    status.value = 'You are on Santa’s list!'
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
  <section class="card stack santa-list">
    <div class="santa-head">
      <ScrollText aria-hidden="true" :size="42" :stroke-width="2" />
      <div>
        <p class="eyebrow">Santa’s list</p>
        <h1>Sign Santa’s list</h1>
        <p>Add your name, leave a Christmas note, and make the nice list.</p>
      </div>
    </div>
    <form class="stack santa-form" @submit.prevent="submit">
      <label>Name on the list <input v-model="name" maxlength="40" required autocomplete="name" placeholder="Your name"></label>
      <label>Your Christmas note <textarea v-model="text" maxlength="500" rows="4" required placeholder="Dear Santa, this party is…"></textarea></label>
      <label class="santa-photo"><span><Camera aria-hidden="true" :size="20" :stroke-width="2" /> Add a photo (optional)</span><input type="file" accept="image/*" :disabled="busy" @change="select"></label>
      <img v-if="image" :src="image" alt="Your guestbook photo preview" class="photo santa-preview">
      <button :disabled="busy || !name.trim() || !text.trim()"><PenLine aria-hidden="true" :size="20" :stroke-width="2" /> Add me to Santa’s list</button>
    </form>
    <p v-if="status" role="status" class="santa-status"><Star aria-hidden="true" :size="18" :stroke-width="2" /> {{ status }}</p>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
  </section>

  <section class="stack guestbook-list santa-signings" aria-label="Guestbook signings">
    <h2><Gift aria-hidden="true" :size="26" :stroke-width="2" /> The nice list</h2>
    <p v-if="busy && !entries.length">Loading signings…</p>
    <p v-else-if="!entries.length">No signings yet. Be the first name on Santa’s list.</p>
    <ol v-else class="santa-entries">
      <li v-for="(entry, index) in entries" :key="entry.id" class="santa-entry">
        <span class="santa-number">{{ index + 1 }}</span>
        <div class="santa-entry-copy">
          <p class="guestbook-meta"><strong>{{ entry.name }}</strong><span v-if="when(entry.createdAt)"> · {{ when(entry.createdAt) }}</span></p>
          <p class="guestbook-message">{{ entry.message }}</p>
        </div>
        <img v-if="entry.image" :src="entry.image" :alt="`Photo from ${entry.name}`" class="photo santa-thumb">
      </li>
    </ol>
  </section>
</template>
