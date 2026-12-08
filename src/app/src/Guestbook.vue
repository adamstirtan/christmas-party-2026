<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { PenLine } from '@lucide/vue'
import { api, useAction, type GuestbookEntry } from './api'
import SigningSheet from './SigningSheet.vue'

const route = useRoute()
const entries = ref<GuestbookEntry[]>([])
const status = ref('')
const signingOpen = ref(false)
const { busy, error, run } = useAction()

function sortEntries(list: GuestbookEntry[]) {
  return [...list].sort((a, b) => new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime())
}
function load() {
  return run(async () => { entries.value = sortEntries(await api<GuestbookEntry[]>('guestbook')) })
}
function onSigned() {
  signingOpen.value = false
  status.value = 'Signed. Thanks for leaving a note.'
  void load()
}
function when(value: string) {
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? '' : date.toLocaleString([], { month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' })
}
onMounted(() => { if (route.query.sign === '1') signingOpen.value = true })
void load()
</script>

<template>
  <p class="eyebrow">Guestbook</p>
  <section class="guestbook-sign-callout">
    <div>
      <h1>Signatures</h1>
    </div>
    <button type="button" @click="signingOpen = true"><PenLine aria-hidden="true" :size="20" :stroke-width="2" /> Sign the guest book</button>
  </section>

  <p v-if="status" role="status" class="guestbook-status">{{ status }}</p>
  <p v-if="error" role="alert" class="error">{{ error }}</p>

  <section class="stack guestbook-pages" aria-label="Guestbook signings">
    <p v-if="busy && !entries.length">Loading signings…</p>
    <p v-else-if="!entries.length" class="guestbook-empty-page">No signings yet. Be the first to sign the book.</p>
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

  <SigningSheet v-if="signingOpen" @close="signingOpen = false" @signed="onSigned" />
</template>
