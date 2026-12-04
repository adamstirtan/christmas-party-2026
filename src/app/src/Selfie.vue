<script setup lang="ts">
import { ref } from 'vue'
import { api, message, useAction } from './api'

const image = ref('')
const submitted = ref(false)
const { busy, error, run } = useAction()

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
    await api('photos', { image: image.value })
    submitted.value = true
    image.value = ''
  })
}
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Station · Photo challenge</p>
    <h1>Selfie Booth</h1>
    <p v-if="submitted" role="status">Photo submitted! Once approved, it will appear on the projector and earn points.</p>
    <template v-else>
      <p>Strike a pose. Only share photos of people who agree to appear on the party scoreboard.</p>
      <label>Take a selfie <input type="file" accept="image/*" capture="user" :disabled="busy" @change="select"></label>
      <label>Or choose an image <input type="file" accept="image/*" :disabled="busy" @change="select"></label>
      <img v-if="image" :src="image" alt="Your photo preview" class="photo">
      <button :disabled="busy || !image" @click="submit">Submit for approval</button>
    </template>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
  </section>
</template>
