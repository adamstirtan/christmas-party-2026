<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { ArrowLeft, Snowflake } from '@lucide/vue'
import { player } from './api'
import { partyName } from './party'

const route = useRoute()
const isScreensaver = computed(() => route.path === '/screensaver')
const snowCanvas = ref<HTMLCanvasElement>()
type Flake = { x: number; y: number; radius: number; speed: number; sway: number; phase: number; rotation: number; spin: number; opacity: number; shape: number }
let flakes: Flake[] = []
let ground: number[] = []
let frame = 0
type Spray = { x: number; y: number; vx: number; vy: number; radius: number; life: number }
let spray: Spray[] = []
let blowerActive = false
let blowerX = -80
let blowerDir = 1
let nextBlowerAt = 0
let width = 0
let height = 0
const binSize = 8
const maxPile = 92

function makeFlake(top = false): Flake {
  const radius = 2 + Math.random() * 7
  return {
    x: Math.random() * width,
    y: top ? -radius - Math.random() * height * 0.35 : Math.random() * height,
    radius,
    speed: 22 + radius * 7 + Math.random() * 24,
    sway: 8 + Math.random() * 22,
    phase: Math.random() * Math.PI * 2,
    rotation: Math.random() * Math.PI * 2,
    spin: (Math.random() - 0.5) * 1.4,
    opacity: 0.35 + Math.random() * 0.6,
    shape: Math.floor(Math.random() * 4),
  }
}

function groundAt(x: number) {
  const index = Math.max(0, Math.min(ground.length - 1, Math.floor(x / binSize)))
  return ground[index] ?? 0
}

function addSnow(x: number, radius: number) {
  const center = Math.floor(x / binSize)
  const amount = Math.max(1.8, radius * 0.75)
  for (let offset = -3; offset <= 3; offset++) {
    const index = center + offset
    if (index < 0 || index >= ground.length) continue
    const falloff = 1 - Math.abs(offset) / 4
    ground[index] = Math.min(maxPile, ground[index] + amount * falloff)
  }
}

function drawFlake(context: CanvasRenderingContext2D, flake: Flake) {
  context.save()
  context.translate(flake.x, flake.y)
  context.rotate(flake.rotation)
  context.globalAlpha = flake.opacity
  context.strokeStyle = '#efffff'
  context.fillStyle = '#efffff'
  context.lineWidth = Math.max(1, flake.radius * 0.18)
  context.lineCap = 'round'
  if (flake.shape === 0) {
    context.beginPath()
    context.arc(0, 0, flake.radius * 0.55, 0, Math.PI * 2)
    context.fill()
  } else {
    const arms = flake.shape === 3 ? 4 : 6
    for (let arm = 0; arm < arms; arm++) {
      const angle = arm * Math.PI * 2 / arms
      const x = Math.cos(angle) * flake.radius
      const y = Math.sin(angle) * flake.radius
      context.beginPath()
      context.moveTo(0, 0)
      context.lineTo(x, y)
      context.stroke()
      if (flake.shape === 2) {
        for (const side of [-1, 1]) {
          const branchAngle = angle + side * 0.65
          const bx = Math.cos(angle) * flake.radius * 0.55
          const by = Math.sin(angle) * flake.radius * 0.55
          context.beginPath()
          context.moveTo(bx, by)
          context.lineTo(bx + Math.cos(branchAngle) * flake.radius * 0.34, by + Math.sin(branchAngle) * flake.radius * 0.34)
          context.stroke()
        }
      }
    }
    context.beginPath()
    context.arc(0, 0, Math.max(1, flake.radius * 0.16), 0, Math.PI * 2)
    context.fill()
  }
  context.restore()
}

function clearSnowAt(x: number) {
  const center = Math.floor(x / binSize)
  for (let offset = -2; offset <= 2; offset++) {
    const index = center + offset
    if (index < 0 || index >= ground.length) continue
    ground[index] = Math.min(ground[index], 2 + Math.random() * 1.5)
  }
}

function drawBlower(context: CanvasRenderingContext2D, seconds: number) {
  const baseY = height - 3
  context.save()
  context.translate(blowerX, baseY)
  context.scale(blowerDir, 1)
  const step = Math.sin(seconds * 9) * 3
  context.lineCap = 'round'
  context.strokeStyle = '#24365e'
  context.lineWidth = 4
  context.beginPath(); context.moveTo(-6, -16); context.lineTo(-9 + step, -1); context.stroke()
  context.beginPath(); context.moveTo(-6, -16); context.lineTo(-3 - step, -1); context.stroke()
  context.fillStyle = '#d64541'
  context.beginPath(); context.roundRect(-12, -34, 13, 20, 5); context.fill()
  context.fillStyle = '#f2c79b'
  context.beginPath(); context.arc(-6, -40, 6, 0, Math.PI * 2); context.fill()
  context.fillStyle = '#ffd681'
  context.beginPath(); context.roundRect(-13, -47, 14, 5, 2); context.fill()
  context.strokeStyle = '#d64541'
  context.lineWidth = 4
  context.beginPath(); context.moveTo(-1, -28); context.lineTo(10, -20); context.stroke()
  context.fillStyle = '#ffb35c'
  context.beginPath(); context.roundRect(8, -20, 24, 16, 4); context.fill()
  context.fillStyle = '#24365e'
  context.beginPath(); context.roundRect(24, -30, 6, 13, 2); context.fill()
  context.fillStyle = '#10291f'
  context.beginPath(); context.arc(14, -3, 4, 0, Math.PI * 2); context.fill()
  context.beginPath(); context.arc(28, -3, 4, 0, Math.PI * 2); context.fill()
  context.restore()
}

function updateBlower(context: CanvasRenderingContext2D, now: number) {
  if (!blowerActive && now >= nextBlowerAt) {
    blowerActive = true
    blowerDir = blowerDir * -1
    blowerX = blowerDir > 0 ? -70 : width + 70
  }
  if (blowerActive) {
    blowerX += blowerDir * 1.05
    clearSnowAt(blowerX + blowerDir * 24)
    for (let i = 0; i < 3; i++) {
      spray.push({
        x: blowerX + blowerDir * 27,
        y: height - 30,
        vx: blowerDir * (1.6 + Math.random() * 1.8),
        vy: -(2.6 + Math.random() * 2.2),
        radius: 1.4 + Math.random() * 2.4,
        life: 1,
      })
    }
    if (blowerX < -90 || blowerX > width + 90) {
      blowerActive = false
      nextBlowerAt = now + 30000 + Math.random() * 25000
    }
  }
  spray = spray.filter(particle => particle.life > 0 && particle.y < height)
  context.save()
  context.fillStyle = '#efffff'
  for (const particle of spray) {
    particle.x += particle.vx
    particle.y += particle.vy
    particle.vy += 0.09
    particle.life -= 0.012
    context.globalAlpha = Math.max(0, particle.life) * 0.9
    context.beginPath(); context.arc(particle.x, particle.y, particle.radius, 0, Math.PI * 2); context.fill()
  }
  context.restore()
  if (blowerActive) drawBlower(context, now / 1000)
}

function drawGround(context: CanvasRenderingContext2D) {
  if (!ground.length) return
  context.save()
  context.globalAlpha = 0.94
  context.fillStyle = '#efffff'
  context.beginPath()
  context.moveTo(0, height)
  for (let index = 0; index < ground.length; index++) {
    const x = index * binSize
    const y = height - ground[index]
    if (index === 0) context.lineTo(x, y)
    else {
      const previousX = (index - 1) * binSize
      const previousY = height - ground[index - 1]
      context.quadraticCurveTo(previousX, previousY, (previousX + x) / 2, (previousY + y) / 2)
    }
  }
  context.lineTo(width, height - ground[ground.length - 1])
  context.lineTo(width, height)
  context.closePath()
  context.fill()
  context.restore()
}

function resizeSnow() {
  const canvas = snowCanvas.value
  if (!canvas) return
  const ratio = Math.min(2, window.devicePixelRatio || 1)
  width = window.innerWidth
  height = window.innerHeight
  canvas.width = Math.round(width * ratio)
  canvas.height = Math.round(height * ratio)
  canvas.style.width = `${width}px`
  canvas.style.height = `${height}px`
  const context = canvas.getContext('2d')
  context?.setTransform(ratio, 0, 0, ratio, 0, 0)
  const average = ground.length ? ground.reduce((sum, value) => sum + value, 0) / ground.length : 10
  ground = Array.from({ length: Math.ceil(width / binSize) + 1 }, () => average)
  const count = Math.max(42, Math.min(110, Math.round(width / 14)))
  flakes = Array.from({ length: count }, () => makeFlake())
}

function tickSnow(now: number) {
  const canvas = snowCanvas.value
  const context = canvas?.getContext('2d')
  if (!canvas || !context) return
  context.clearRect(0, 0, width, height)
  drawGround(context)
  const seconds = now / 1000
  for (const flake of flakes) {
    flake.y += flake.speed / 60
    flake.x += Math.sin(seconds * 1.4 + flake.phase) * flake.sway / 60
    flake.rotation += flake.spin / 60
    if (flake.x < -12) flake.x = width + 12
    if (flake.x > width + 12) flake.x = -12
    const floor = height - groundAt(flake.x) - flake.radius * 0.35
    if (flake.y >= floor) {
      addSnow(flake.x, flake.radius)
      Object.assign(flake, makeFlake(true))
    }
    drawFlake(context, flake)
  }
  updateBlower(context, now)
  frame = requestAnimationFrame(tickSnow)
}

onMounted(() => {
  resizeSnow()
  window.addEventListener('resize', resizeSnow)
  const canvas = snowCanvas.value
  const context = canvas?.getContext('2d')
  if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
    if (context) {
      ground = ground.map(() => 18)
      drawGround(context)
      flakes.slice(0, 24).forEach(flake => drawFlake(context, flake))
    }
    return
  }
  nextBlowerAt = performance.now() + 15000
  frame = requestAnimationFrame(tickSnow)
})

onBeforeUnmount(() => {
  cancelAnimationFrame(frame)
  window.removeEventListener('resize', resizeSnow)
})
</script>

<template>
  <canvas v-if="$route.path !== '/print-qr'" ref="snowCanvas" class="snow" :class="{ 'snow--screensaver': isScreensaver }" aria-hidden="true"></canvas>
  <RouterView v-if="isScreensaver" :key="$route.path" />
  <header v-if="!isScreensaver" class="party-header">
    <div class="nav">
      <RouterLink to="/" class="brand"><Snowflake aria-hidden="true" :size="20" :stroke-width="2" /> {{ partyName }}</RouterLink>
      <nav aria-label="Party navigation">
        <RouterLink to="/stations" :class="{ 'nav-current': $route.meta.player || $route.path.startsWith('/station/') }">Games</RouterLink>
        <RouterLink to="/display">Scoreboard</RouterLink>
        <RouterLink to="/guestbook">Guestbook</RouterLink>
      </nav>
    </div>
    <div class="nav-lights" aria-hidden="true"><span v-for="n in 28" :key="n" :style="`--i:${n}`"></span></div>
  </header>
  <main v-if="!isScreensaver" class="page">
    <RouterLink v-if="$route.meta.player || $route.path.startsWith('/station/')" class="back-link" to="/stations"><ArrowLeft aria-hidden="true" :size="18" :stroke-width="2" /> All games</RouterLink>
    <section v-if="$route.meta.player && !player" class="card stack">
      <h1>Join the party to play</h1>
      <p>Enter your name and we'll bring you right back to this game.</p>
      <RouterLink class="button" :to="{ path: '/', query: { next: $route.fullPath } }">Join the party</RouterLink>
    </section>
    <RouterView v-else :key="$route.path" />
  </main>
</template>
