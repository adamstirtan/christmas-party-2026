<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref } from 'vue'
import { Camera, Gift, Snowflake, Sparkles, Star } from '@lucide/vue'
import { api, message, useAction } from './api'

type Border = 'candy' | 'snow' | 'holly' | 'gold'
const borders: { id: Border; name: string }[] = [
  { id: 'candy', name: 'Candy cane' },
  { id: 'snow', name: 'Snow globe' },
  { id: 'holly', name: 'Holly wreath' },
  { id: 'gold', name: 'Gold star' },
]
const image = ref('')
const submitted = ref(false)
const cameraOn = ref(false)
const cameraFailed = ref(false)
const border = ref<Border>('candy')
const video = ref<HTMLVideoElement>()
const { busy, error, run } = useAction()
let stream: MediaStream | undefined
let source: HTMLCanvasElement | undefined

function stopCamera() {
  stream?.getTracks().forEach(track => track.stop())
  stream = undefined
  cameraOn.value = false
}

function drawStar(context: CanvasRenderingContext2D, x: number, y: number, radius: number) {
  context.beginPath()
  for (let i = 0; i < 10; i++) {
    const angle = -Math.PI / 2 + i * Math.PI / 5
    const r = i % 2 ? radius * 0.45 : radius
    const px = x + Math.cos(angle) * r
    const py = y + Math.sin(angle) * r
    if (i === 0) context.moveTo(px, py)
    else context.lineTo(px, py)
  }
  context.closePath()
  context.fill()
}

function drawBorder(context: CanvasRenderingContext2D, width: number, height: number) {
  const frame = Math.max(18, width * 0.045)
  context.save()
  if (border.value === 'candy') {
    context.fillStyle = '#b7373f'
    context.fillRect(0, 0, width, frame)
    context.fillRect(0, height - frame, width, frame)
    context.fillRect(0, 0, frame, height)
    context.fillRect(width - frame, 0, frame, height)
    context.strokeStyle = '#fff7df'
    context.lineWidth = frame * 0.32
    for (let x = -height; x < width + height; x += frame * 1.4) {
      context.beginPath()
      context.moveTo(x, 0)
      context.lineTo(x + height, height)
      context.stroke()
    }
    context.strokeStyle = '#7a1f28'
    context.lineWidth = 4
    context.strokeRect(frame / 2, frame / 2, width - frame, height - frame)
  } else if (border.value === 'snow') {
    context.strokeStyle = '#efffff'
    context.lineWidth = frame
    context.strokeRect(frame / 2, frame / 2, width - frame, height - frame)
    context.fillStyle = '#ffffff'
    const dots = [[0.08, 0.08], [0.92, 0.1], [0.1, 0.9], [0.9, 0.9], [0.5, 0.06], [0.06, 0.5], [0.94, 0.52], [0.5, 0.94]]
    for (const [x, y] of dots) {
      context.beginPath()
      context.arc(width * x, height * y, frame * 0.34, 0, Math.PI * 2)
      context.fill()
    }
  } else if (border.value === 'holly') {
    context.strokeStyle = '#2f7d4f'
    context.lineWidth = frame
    context.strokeRect(frame / 2, frame / 2, width - frame, height - frame)
    context.fillStyle = '#b7373f'
    const corners = [[0.06, 0.06], [0.94, 0.06], [0.06, 0.94], [0.94, 0.94]]
    for (const [x, y] of corners) {
      for (const [dx, dy] of [[0, 0], [0.025, 0.018], [-0.02, 0.028]]) {
        context.beginPath()
        context.arc(width * (x + dx), height * (y + dy), frame * 0.22, 0, Math.PI * 2)
        context.fill()
      }
    }
  } else {
    context.strokeStyle = '#ffd681'
    context.lineWidth = frame
    context.strokeRect(frame / 2, frame / 2, width - frame, height - frame)
    context.lineWidth = 4
    context.strokeRect(frame * 1.15, frame * 1.15, width - frame * 2.3, height - frame * 2.3)
    context.fillStyle = '#ffd681'
    for (const [x, y] of [[0.06, 0.06], [0.94, 0.06], [0.06, 0.94], [0.94, 0.94]]) drawStar(context, width * x, height * y, frame * 0.55)
  }
  context.restore()
}

function compose() {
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
    drawBorder(context, size, size)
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
  try { compose() } catch (cause) { error.value = message(cause) }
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
    error.value = 'Camera is unavailable. Add one photo instead.'
  } finally { busy.value = false }
}

function capture() {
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
    compose()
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
      compose()
    } finally { bitmap.close() }
  } catch (cause) { error.value = message(cause) }
  finally { busy.value = false }
}

function submit() {
  return run(async () => {
    await api('photos', { image: image.value })
    submitted.value = true
    image.value = ''
    source = undefined
    stopCamera()
  })
}

onBeforeUnmount(stopCamera)
</script>

<template>
  <section class="card stack photobooth">
    <p class="eyebrow">Station · Photo challenge</p>
    <h1>Selfie Booth</h1>
    <p v-if="submitted" role="status">Photo submitted! Once approved, it will appear on the projector and earn points.</p>
    <template v-else>
      <p>Pick a Christmas border, strike a pose, and send one photo to the projector. Only share photos of people who agree to appear on the party scoreboard.</p>
      <div class="border-picker" aria-label="Christmas border">
        <button v-for="item in borders" :key="item.id" type="button" class="secondary" :class="{ selected: border === item.id }" :aria-pressed="border === item.id" @click="pickBorder(item.id)">{{ item.name }}</button>
      </div>
      <div class="booth-frame" :class="`frame--${border}`">
        <video v-if="cameraOn" ref="video" muted autoplay playsinline></video>
        <img v-else-if="image" :src="image" alt="Your photobooth preview">
        <div v-else class="booth-placeholder"><Camera aria-hidden="true" :size="54" :stroke-width="2" /><span>Your photobooth preview will appear here.</span></div>
        <div v-if="cameraOn" class="booth-overlay" aria-hidden="true">
          <Snowflake v-if="border === 'snow'" :size="34" :stroke-width="2" />
          <Gift v-else-if="border === 'holly'" :size="34" :stroke-width="2" />
          <Star v-else-if="border === 'gold'" :size="34" :stroke-width="2" />
          <Sparkles v-else :size="34" :stroke-width="2" />
        </div>
      </div>
      <div class="actions">
        <button v-if="!cameraOn && !image" :disabled="busy" @click="startCamera"><Camera aria-hidden="true" :size="20" :stroke-width="2" /> Start photobooth</button>
        <button v-if="cameraOn" :disabled="busy" @click="capture">Capture photo</button>
        <button v-if="image" class="secondary" :disabled="busy" @click="startCamera">Retake</button>
        <button :disabled="busy || !image" @click="submit">Submit for approval</button>
      </div>
      <label v-if="cameraFailed" class="booth-upload">Add one photo <input type="file" accept="image/*" :disabled="busy" @change="select"></label>
    </template>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
  </section>
</template>
