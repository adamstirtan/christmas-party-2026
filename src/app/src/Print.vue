<script setup lang="ts">
import { computed, ref } from 'vue'
import { Eye, Printer, RotateCcw } from '@lucide/vue'
import { api, useAction, type Station } from './api'
import Qr from './Qr.vue'
import { partyName } from './party'

const stations = ref<Station[]>([])
const tokens = ref<{ slug: string; token: string }[]>([])
const origin = ref(location.origin)
const pin = ref('')
const { busy, error, run } = useAction()
const base = computed(() => {
  try { const url = new URL(origin.value); return ['http:', 'https:'].includes(url.protocol) ? url.origin : '' }
  catch { return '' }
})
const codes = computed(() => stations.value.filter(s => s.active && s.type === 'hidden').flatMap((station, index) => {
  const token = tokens.value.find(item => item.slug === station.slug)?.token
  if (!token) return []
  const path = `/hidden/${encodeURIComponent(station.slug)}?token=${encodeURIComponent(token)}`
  return [{ name: `Hidden QR code ${index + 1} of 6`, url: base.value + path }]
}))
function load() { return run(async () => { stations.value = await api<Station[]>('stations') }) }
function unlock() { return run(async () => { tokens.value = await api('manage/hidden-codes', undefined, pin.value); pin.value = '' }) }
function print() { window.print() }
void load()
</script>

<template>
  <div class="no-print stack">
    <p class="eyebrow">Host tools</p><h1>Print hidden QR codes</h1><p>Six codes to hide around the house. Scanning one awards points on a celebration splash screen. Enter the admin PIN to reveal them.</p>
    <label>Party site address <input v-model="origin" type="url"></label>
    <form class="actions" @submit.prevent="unlock"><label>Admin PIN for hidden codes <input v-model="pin" type="password" maxlength="128" required></label><button :disabled="busy"><Eye aria-hidden="true" :size="20" :stroke-width="2" /> Reveal hidden codes</button></form>
    <p v-if="error" class="error" role="alert">{{ error }}</p><button v-if="error && !stations.length" @click="load"><RotateCcw aria-hidden="true" :size="20" :stroke-width="2" /> Retry loading stations</button>
    <p v-if="!base" class="error">Enter a valid HTTP or HTTPS address.</p>
    <button :disabled="!base || busy" @click="print"><Printer aria-hidden="true" :size="20" :stroke-width="2" /> Print signs</button>
  </div>
  <div v-if="base" class="signs">
    <section class="card sign"><p class="eyebrow">{{ partyName }}</p><h2>Join the party</h2><img class="qr" src="/join-qr.png" alt="Scan for Join the party" width="400" height="400"><p>Scan with your phone camera</p></section>
    <section v-for="code in codes" :key="code.url" class="card sign"><p class="eyebrow">{{ partyName }}</p><h2>{{ code.name }}</h2><Qr :url="code.url" :label="`Scan for ${code.name}`" /><p>You found a secret code. Scan it for points.</p></section>
  </div>
</template>
