<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref } from 'vue'
import { Camera, X } from '@lucide/vue'
import { api, message, player, useAction } from './api'

const emit = defineEmits<{ signed: [], close: [] }>()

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
const cameraOn = ref(false)
const border = ref<Border>('gold')
const video = ref<HTMLVideoElement>()
const signatureInput = ref<HTMLInputElement>()
const noteInput = ref<HTMLTextAreaElement>()
const { busy, error, run } = useAction()
let stream: MediaStream | undefined
let source: HTMLCanvasElement | undefined
const frameImages = new Map<Border, Promise<HTMLImageElement>>()

function stopCamera() {
  stream?.getTracks().forEach(track => track.stop())
  stream = undefined
  cameraOn.value = false
}
function currentBorder() { return borders.find(item => item.id === border.value) ?? borders[0] }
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
    context.drawImage(await loadFrame(), 0, 0, frame.width, frame.height)
    for (const quality of [0.82, 0.62, 0.42]) {
      const candidate = canvas.toDataURL('image/jpeg', quality)
      if (candidate.length <= 100_000) { image.value = candidate; return }
    }
  }
  throw new Error('This photo could not be compressed. Try again.')
}
function selectFrame(next: Border) {
  border.value = next
  if (!name.value.trim()) { error.value = 'Add your name first, then select a frame.'; signatureInput.value?.focus(); return }
  if (!text.value.trim()) { error.value = 'Add a note first, then select a frame.'; noteInput.value?.focus(); return }
  void startCamera()
}
async function startCamera() {
  error.value = ''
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
    error.value = 'Camera is unavailable on this device.'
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
    await run(async () => {
      await api('guestbook', { name: name.value, message: text.value, image: image.value })
      emit('signed')
    })
  } catch (cause) { error.value = message(cause) }
}
function close() { stopCamera(); emit('close') }
onBeforeUnmount(stopCamera)
void nextTick(() => noteInput.value?.focus())
</script>

<template>
  <Teleport to="body">
    <div class="guestbook-sheet-backdrop" @click.self="close">
      <article class="guestbook-open-book" role="dialog" aria-modal="true" aria-label="Sign the guest book">
        <button type="button" class="guestbook-close" aria-label="Close guest book" @click="close"><X aria-hidden="true" :size="22" :stroke-width="2" /></button>
        <form class="guestbook-page-form stack" @submit.prevent>
          <input ref="signatureInput" v-model="name" maxlength="40" required autocomplete="name" aria-label="Your name" placeholder="Your name">
          <textarea ref="noteInput" v-model="text" maxlength="500" rows="4" required aria-label="Your note" placeholder="Write a note for the hosts, like a favourite memory from tonight or a Merry Christmas wish."></textarea>
          <div class="guestbook-frame-picker stack">
            <p class="guestbook-frame-label">Select a frame and take photo</p>
            <div class="border-picker" aria-label="Select a frame and take photo">
              <button v-for="item in borders" :key="item.id" type="button" class="frame-tile" :class="{ selected: border === item.id && cameraOn }" :disabled="busy" :aria-label="item.name" @click="selectFrame(item.id)"><img :src="item.src" alt="" class="border-thumb"><span>{{ item.name }}</span></button>
            </div>
          </div>
          <div v-if="cameraOn" class="booth-frame" :style="{ '--frame-ratio': String(currentBorder().width / currentBorder().height) }">
            <video ref="video" muted autoplay playsinline></video>
            <img :src="currentBorder().src" alt="" class="booth-frame-overlay" aria-hidden="true">
          </div>
          <p v-if="error" role="alert" class="error">{{ error }}</p>
          <button v-if="cameraOn" type="button" class="guestbook-take-photo" :disabled="busy" @click="capture"><Camera aria-hidden="true" :size="20" :stroke-width="2" /> Capture photo</button>
        </form>
      </article>
    </div>
  </Teleport>
</template>
