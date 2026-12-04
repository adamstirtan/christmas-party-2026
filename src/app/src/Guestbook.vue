<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref } from 'vue'
import { BookOpen, Camera, PenLine } from '@lucide/vue'
import { api, message, player, useAction, type GuestbookEntry } from './api'

type Border = 'gold' | 'merry' | 'wreath' | 'snow'
const borders: { id: Border; name: string; src: string }[] = [
  { id: 'gold', name: 'Vintage gold', src: '/selfie-frames/vintage-gold.png' },
  { id: 'merry', name: 'Merry Christmas', src: '/selfie-frames/merry-christmas.png' },
  { id: 'wreath', name: 'Vintage wreath', src: '/selfie-frames/vintage-wreath.png' },
  { id: 'snow', name: 'Snowflake corners', src: '/selfie-frames/snowflake-corners.png' },
]
const name = ref(player.value?.name ?? '')
const text = ref('')
const image = ref('')
const entries = ref<GuestbookEntry[]>([])
const status = ref('')
const cameraOn = ref(false)
const cameraFailed = ref(false)
const border = ref<Border>('gold')
const video = ref<HTMLVideoElement>()
const { busy, error, run } = useAction()
let stream: MediaStream | undefined
let source: HTMLCanvasElement | undefined
const frameImages = new Map<Border, Promise<HTMLImageElement>>()

function load() {
  return run(async () => { entries.value = await api<GuestbookEntry[]>('guestbook') })
}

function stopCamera() {
  stream?.getTracks().forEach(track => track.stop())
  stream = undefined
  cameraOn.value = false
}

function currentBorder() {
  return borders.find(item => item.id === border.value) ?? borders[0]
}

function loadFrame() {
  const item = currentBorder()
  let loading = frameImages.get(item.id)
  if (!loading) {
    loading = new Promise<HTMLImageElement>((resolve, reject) => {
      const frame = new Image()
      frame.onload = () => resolve(frame)
      frame.onerror = () => reject(new Error('The selected frame could not be loaded.'))
      frame.src = item.src
    })
    frameImages.set(item.id, loading)
  }
  return loading
}

async function drawBorder(context: CanvasRenderingContext2D, width: number, height: number) {
  const frame = await loadFrame()
  if (border.value === 'wreath') {
    const scale = Math.max(width / frame.naturalWidth, height / frame.naturalHeight)
    const drawWidth = frame.naturalWidth * scale
    const drawHeight = frame.naturalHeight * scale
    context.drawImage(frame, (width - drawWidth) / 2, (height - drawHeight) / 2, drawWidth, drawHeight)
  } else {
    context.drawImage(frame, 0, 0, width, height)
  }
}

async function compose() {
  if (!source) return
  const canvas = document.createElement('canvas')
  const context = canvas.getContext('2d')
  if (!context) throw new Error('Photo preview is not available on this device.')
  for (const size of [720, 560, 420, 320]) {
    canvas.width = size
    canvas.height = size
    context.fillStyle = '#10291f'
    context.fillRect(0, 0, size, size)
    context.drawImage(source, 0, 0, size, size)
    await drawBorder(context, size, size)
    for (const quality of [0.82, 0.62, 0.42]) {
      const candidate = canvas.toDataURL('image/jpeg', quality)
      if (candidate.length <= 100_000) { image.value = candidate; return }
    }
  }
  throw new Error('This photo could not be compressed. Try again.')
}

function pickBorder(next: Border) {
  border.value = next
  if (!image.value) return
  void compose().catch(cause => { error.value = message(cause) })
}

async function startCamera() {
  error.value = ''
  cameraFailed.value = false
  image.value = ''
  source = undefined
  busy.value = true
  try {
    if (!navigator.mediaDevices?.getUserMedia) throw new Error('Camera unavailable')
    stopCamera()
    stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'user', width: { ideal: 720 }, height: { ideal: 720 } }, audio: false })
    cameraOn.value = true
    await nextTick()
    if (!video.value) throw new Error('Camera preview unavailable')
    video.value.srcObject = stream
    await video.value.play()
  } catch {
    stopCamera()
    cameraFailed.value = true
    error.value = 'Camera is unavailable. Choose a photo instead.'
  } finally { busy.value = false }
}

async function capture() {
  const element = video.value
  if (!element || element.readyState < 2) return
  try {
    const size = 720
    const canvas = document.createElement('canvas')
    canvas.width = size
    canvas.height = size
    const context = canvas.getContext('2d')
    if (!context) throw new Error('Photo capture is not available on this device.')
    const side = Math.min(element.videoWidth, element.videoHeight)
    const sx = (element.videoWidth - side) / 2
    const sy = (element.videoHeight - side) / 2
    context.translate(size, 0)
    context.scale(-1, 1)
    context.drawImage(element, sx, sy, side, side, 0, 0, size, size)
    source = canvas
    await compose()
    stopCamera()
  } catch (cause) { error.value = message(cause) }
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
      const size = 720
      const canvas = document.createElement('canvas')
      canvas.width = size
      canvas.height = size
      const context = canvas.getContext('2d')
      if (!context) throw new Error('Photo preview is not available on this device.')
      const side = Math.min(bitmap.width, bitmap.height)
      context.drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, size, size)
      source = canvas
      await compose()
    } finally { bitmap.close() }
  } catch (cause) { error.value = message(cause) }
  finally { busy.value = false }
}

function removePhoto() {
  image.value = ''
  source = undefined
  stopCamera()
}

function submit() {
  return run(async () => {
    await api('guestbook', { name: name.value, message: text.value, image: image.value })
    text.value = ''
    removePhoto()
    status.value = 'Signed. Thanks for leaving a note.'
    entries.value = await api<GuestbookEntry[]>('guestbook')
  })
}

function when(value: string) {
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleString([], { month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' })
}

onBeforeUnmount(stopCamera)
void load()
</script>

<template>
  <section class="guestbook-book">
    <div class="guestbook-cover-head">
      <BookOpen aria-hidden="true" :size="44" :stroke-width="2" />
      <div>
        <p class="eyebrow">Stirtan Christmas Party 2026</p>
        <h1>Guest Book</h1>
        <p>Sign the book, leave a note, and add a framed photo if you like.</p>
      </div>
    </div>
    <form class="guestbook-page-form stack" @submit.prevent="submit">
      <label>Signature <input v-model="name" maxlength="40" required autocomplete="name" placeholder="Your name"></label>
      <label>Note <textarea v-model="text" maxlength="500" rows="4" required placeholder="Merry Christmas!"></textarea></label>
      <fieldset class="guestbook-photo-box stack">
        <legend>Framed photo (optional)</legend>
        <div class="border-picker" aria-label="Photo frame">
          <button v-for="item in borders" :key="item.id" type="button" class="secondary" :class="{ selected: border === item.id }" :aria-pressed="border === item.id" @click="pickBorder(item.id)"><img :src="item.src" alt="" class="border-thumb">{{ item.name }}</button>
        </div>
        <div class="booth-frame" :class="`frame--${border}`">
          <video v-if="cameraOn" ref="video" muted autoplay playsinline></video>
          <img v-else-if="image" :src="image" alt="Your framed guestbook photo preview">
          <div v-else class="booth-placeholder"><Camera aria-hidden="true" :size="54" :stroke-width="2" /><span>Your framed photo will appear here.</span></div>
          <img v-if="cameraOn" :src="currentBorder().src" alt="" class="booth-frame-overlay" aria-hidden="true">
        </div>
        <div class="actions">
          <button v-if="!cameraOn && !image" type="button" :disabled="busy" @click="startCamera"><Camera aria-hidden="true" :size="20" :stroke-width="2" /> Start camera</button>
          <button v-if="cameraOn" type="button" :disabled="busy" @click="capture">Capture photo</button>
          <button v-if="image" type="button" class="secondary" :disabled="busy" @click="startCamera">Retake</button>
          <button v-if="image" type="button" class="secondary" :disabled="busy" @click="removePhoto">Remove photo</button>
        </div>
        <label class="booth-upload">Choose a photo <input type="file" accept="image/*" :disabled="busy" @change="select"></label>
        <p class="guestbook-photo-note">Photos are framed before they are added to the book.</p>
      </fieldset>
      <button :disabled="busy || !name.trim() || !text.trim()"><PenLine aria-hidden="true" :size="20" :stroke-width="2" /> Sign the guest book</button>
    </form>
    <p v-if="status" role="status" class="guestbook-status">{{ status }}</p>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
  </section>

  <section class="stack guestbook-pages" aria-label="Guestbook signings">
    <h2>Signatures</h2>
    <p v-if="busy && !entries.length">Loading signings…</p>
    <p v-else-if="!entries.length">No signings yet. Be the first to sign the book.</p>
    <ol v-else class="guestbook-entries">
      <li v-for="entry in entries" :key="entry.id" class="guestbook-entry-page">
        <div class="guestbook-entry-copy">
          <p class="guestbook-signature">{{ entry.name }}</p>
          <p class="guestbook-message">{{ entry.message }}</p>
          <p v-if="when(entry.createdAt)" class="guestbook-meta">{{ when(entry.createdAt) }}</p>
        </div>
        <figure v-if="entry.image" class="guestbook-polaroid"><img :src="entry.image" :alt="`Photo from ${entry.name}`"></figure>
      </li>
    </ol>
  </section>
</template>
