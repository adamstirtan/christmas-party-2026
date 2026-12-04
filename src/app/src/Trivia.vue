<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import { api, useAction, type Award } from './api'

interface Round { token: string; seconds: number; questions: { prompt: string; choices: string[] }[] }
const round = ref<Round>()
const result = ref<Award>()
const answers = ref<number[]>([])
const seconds = ref(0)
const { busy, error, run } = useAction()
const question = computed(() => round.value?.questions[answers.value.length])
let timer: number | undefined
let deadline = 0
let active = true

function start() {
  return run(async () => {
    const current = await api<Round>('questions')
    if (!active) return
    answers.value = []
    result.value = undefined
    round.value = current
    seconds.value = current.seconds
    deadline = Date.now() + current.seconds * 1000
    timer = window.setInterval(() => {
      seconds.value = Math.max(0, Math.ceil((deadline - Date.now()) / 1000))
      if (!seconds.value) void submit()
    }, 200)
  })
}

function submit() {
  clearInterval(timer)
  const current = round.value
  if (!current) return
  while (answers.value.length < current.questions.length) answers.value.push(-1)
  return run(async () => { result.value = await api<Award>('trivia/submit', { token: current.token, answers: answers.value }) })
}

function answer(choice: number) {
  if (Date.now() >= deadline) { void submit(); return }
  answers.value.push(choice)
  if (!question.value) void submit()
}

onBeforeUnmount(() => { active = false; clearInterval(timer) })
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Station · Quiz challenge</p><h1>Christmas Trivia</h1>
    <template v-if="!round"><p>Five questions in 45 seconds. Your first completed round counts.</p><button :disabled="busy" @click="start">Start trivia</button></template>
    <template v-else-if="question">
      <p class="eyebrow">Question {{ answers.length + 1 }}/{{ round.questions.length }} · {{ seconds }} seconds</p>
      <h2>{{ question.prompt }}</h2>
      <button v-for="(choice, index) in question.choices" :key="index" class="secondary" @click="answer(index)">{{ choice }}</button>
    </template>
    <p v-else-if="result" role="status">{{ result.score }}/5 correct. {{ result.unchanged ? 'Your previous score still stands.' : `+${result.added} points.` }}</p>
    <p v-else-if="busy" role="status">Checking answers…</p>
    <p v-if="error" role="alert" class="error">{{ error }}</p>
    <div v-if="round && !question && error" class="actions"><button @click="submit">Retry submission</button><button class="secondary" @click="start">Start a new round</button></div>
  </section>
</template>
