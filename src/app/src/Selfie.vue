<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref } from 'vue'
import { Camera } from '@lucide/vue'
import { api, message, useAction } from './api'

type Border = 'gold' | 'merry' | 'wreath' | 'snow'
const borders: { id: Border; name: string; src: string }[] = [
  { id: 'gold', name: 'Vintage gold', src: '/selfie-frames/vintage-gold.png' },
  { id: 'merry', name: 'Merry Christmas', src: '/selfie-frames/merry-christmas.png' },
  { id: 'wreath', name: 'Vintage wreath', src: '/selfie-frames/vintage-wreath.png' },
  { id: 'snow', name: 'Snowflake corners', src: '/selfie-frames/snowflake-corners.png' },
]
const image = ref('')
const submitted = ref(false)
const cameraOn = ref(false)
const cameraFailed = ref(false)
const border = ref<Border>('gold')
const video = ref<HTMLVideoElement>()
const { busy, error, run } = useAction()
let stream: MediaStream | undefined
let source: HTMLCanvasElement | undefined
const frameImages = new Map<Border, Promise<HTMLImageElement>>()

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
      const image = new Image()
      image.onload = () => resolve(image)
      image.onerror = () => reject(new Error('The selected frame could not be loaded.'))
      image.src = item.src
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
    error.value = 'Camera is unavailable. Add one photo instead.'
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
        <button v-for="item in borders" :key="item.id" type="button" class="secondary" :class="{ selected: border === item.id }" :aria-pressed="border === item.id" @click="pickBorder(item.id)"><img :src="item.src" alt="" class="border-thumb">{{ item.name }}</button>
      </div>
      <div class="booth-frame" :class="`frame--${border}`">
        <video v-if="cameraOn" ref="video" muted autoplay playsinline></video>
        <img v-else-if="image" :src="image" alt="Your photobooth preview">
        <div v-else class="booth-placeholder"><Camera aria-hidden="true" :size="54" :stroke-width="2" /><span>Your photobooth preview will appear here.</span></div>
        <img v-if="cameraOn" :src="currentBorder().src" alt="" class="booth-frame-overlay" aria-hidden="true">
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
