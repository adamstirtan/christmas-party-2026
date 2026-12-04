<script setup lang="ts">
import { ref, watch } from 'vue'
import QRCode from 'qrcode'
import { message } from './api'

const props = defineProps<{ url: string; label: string }>()
const image = ref('')
const error = ref('')
watch(() => props.url, async (url, _, onCleanup) => {
  let current = true
  onCleanup(() => { current = false })
  image.value = error.value = ''
  try {
    const generated = await QRCode.toDataURL(url, { width: 400, errorCorrectionLevel: 'M' })
    if (current) image.value = generated
  } catch (cause) { if (current) error.value = message(cause) }
}, { immediate: true })
</script>

<template>
  <img v-if="image" class="qr" :src="image" :alt="label" width="400" height="400">
  <p v-if="error" class="error" role="alert">Could not generate QR: {{ error }}</p>
</template>
