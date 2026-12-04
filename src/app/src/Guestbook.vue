<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref } from 'vue'
import { BookOpen, Camera, PenLine } from '@lucide/vue'
import { api, message, player, useAction, type GuestbookEntry } from './api'

type Border = 'gold' | 'merry' | 'wreath' | 'snow'
const borders: { id: Border; name: string; src: string; width: number; height: number }[] = [
  { id: 'gold', name: 'Vintage gold', src: '/selfie-frames/vintage-gold.png', width: 720, height: 1093 },
  { id: 'merry', name: 'Merry Christmas', src: '/selfie-frames/merry-christmas.png', width: 720, height: 1071 },
  { id: 'wreath', name: 'Vintage wreath', src: '/selfie-frames/vintage-wreath.png', width: 960, height: 720 },
  { id: 'snow', name: 'Snowflake corners', src: '/selfie-frames/snowflake-corners.png', width: 1000, height: 1000 },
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

function frameSize(width: number) {
  const item = currentBorder()
  return { width, height: Math.round(width * item.height / item.width) }
}

function cropToFrame(sourceWidth: number, sourceHeight: number) {
  const item = currentBorder()
  const target = item.width / item.height
  const sourceRatio = sourceWidth / sourceHeight
  if (sourceRatio > target) {
    const width = Math.round(sourceHeight * target)
    return { sx: Math.round((sourceWidth - width) / 2), sy: 0, width, height: sourceHeight }
  }
  const height = Math.round(sourceWidth / target)
  return { sx: 0, sy: Math.round((sourceHeight - height) / 2), width: sourceWidth, height }
}

async function drawBorder(context: CanvasRenderingContext2D, width: number, height: number) {
  const frame = await loadFrame()
  context.drawImage(frame, 0, 0, width, height)
}

async function compose() {
  if (!source) return
  const canvas = document.createElement('canvas')
  const context = canvas.getContext('2d')
  if (!context) throw new Error('Photo preview is not available on this device.')
  for (const size of [720, 560, 420, 320]) {
    const frame = frameSize(size)
    canvas.width = frame.width
    canvas.height = frame.height
    context.fillStyle = '#10291f'
    context.fillRect(0, 0, frame.width, frame.height)
    context.drawImage(source, 0, 0, frame.width, frame.height)
    await drawBorder(context, frame.width, frame.height)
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
    const frame = frameSize(720)
    const canvas = document.createElement('canvas')
    canvas.width = frame.width
    canvas.height = frame.height
    const context = canvas.getContext('2d')
    if (!context) throw new Error('Photo capture is not available on this device.')
    const crop = cropToFrame(element.videoWidth, element.videoHeight)
    context.translate(frame.width, 0)
    context.scale(-1, 1)
    context.drawImage(element, crop.sx, crop.sy, crop.width, crop.height, 0, 0, frame.width, frame.height)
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
      const frame = frameSize(720)
      const canvas = document.createElement('canvas')
      canvas.width = frame.width
      canvas.height = frame.height
      const context = canvas.getContext('2d')
      if (!context) throw new Error('Photo preview is not available on this device.')
      const crop = cropToFrame(bitmap.width, bitmap.height)
      context.drawImage(bitmap, crop.sx, crop.sy, crop.width, crop.height, 0, 0, frame.width, frame.height)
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
          <button v-for="item in borders" :key="item.id" type="button" class="frame-tile" :class="{ selected: border === item.id }" :aria-pressed="border === item.id" :aria-label="item.name" @click="pickBorder(item.id)"><img :src="item.src" alt="" class="border-thumb"><span>{{ item.name }}</span></button>
        </div>
        <div class="booth-frame" :style="{ '--frame-ratio': String(currentBorder().width / currentBorder().height) }">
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
        <label class="booth-upload"><span>Choose from photos</span><input type="file" accept="image/*" :disabled="busy" @change="select"></label>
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
