<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'
import { ArrowLeft, Snowflake } from '@lucide/vue'
import { player } from './api'
import { partyName } from './party'

const snowCanvas = ref<HTMLCanvasElement>()
type Flake = { x: number; y: number; vx: number; vy: number; radius: number; speed: number; sway: number; phase: number; rotation: number; spin: number; opacity: number; shape: number }
let flakes: Flake[] = []
let ground: number[] = []
let frame = 0
let width = 0
let height = 0
let lastSnowTime = 0
let tilt = 0
let wind = 0
let gust = 0
let shakeCharge = 0
let lastMotionMagnitude = 0
const binSize = 8
const maxPile = 92

function makeFlake(top = false): Flake {
  const radius = 2 + Math.random() * 7
  return {
    x: Math.random() * width,
    y: top ? -radius - Math.random() * height * 0.35 : Math.random() * height,
    vx: 0,
    vy: 22 + radius * 7,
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
  const amount = Math.max(0.35, radius * 0.16)
  for (let offset = -3; offset <= 3; offset++) {
    const index = center + offset
    if (index < 0 || index >= ground.length) continue
    const falloff = 1 - Math.abs(offset) / 4
    ground[index] = Math.min(maxPile, ground[index] + amount * falloff)
  }
}

function clamp(value: number, min: number, max: number) {
  return Math.max(min, Math.min(max, value))
}

function flowGround(dt: number) {
  if (ground.length < 2) return
  const next = [...ground]
  const direction = Math.sign(tilt)
  const strength = Math.min(1, Math.abs(tilt))
  for (let index = 0; index < ground.length; index++) {
    if (direction !== 0 && strength > 0.08) {
      const neighbor = index + direction
      if (neighbor >= 0 && neighbor < ground.length) {
        const transfer = Math.min(ground[index] * 0.08, (0.22 + Math.max(0, ground[index] - ground[neighbor]) * 0.05) * strength * dt * 8)
        next[index] -= transfer
        next[neighbor] += transfer
      }
    }
    if (index < ground.length - 1) {
      const difference = ground[index] - ground[index + 1]
      if (Math.abs(difference) > 7) {
        const settle = difference * 0.018 * dt * 60
        next[index] -= settle
        next[index + 1] += settle
      }
    }
  }
  ground = next.map(value => clamp(value, 0, maxPile))
}

function applyShake() {
  if (shakeCharge <= 0) return
  const melt = shakeCharge * 0.12
  ground = ground.map(value => Math.max(0, value - melt * (0.75 + Math.random() * 0.5)))
  shakeCharge *= 0.94
  if (shakeCharge < 0.01) shakeCharge = 0
}

function kickSnow() {
  for (let count = 0; count < 10 && flakes.length; count++) {
    const flake = flakes[Math.floor(Math.random() * flakes.length)]
    flake.vy = -40 - Math.random() * 80
    flake.vx += (Math.random() - 0.5) * 170
  }
}

function onOrientation(event: DeviceOrientationEvent) {
  if (event.gamma === null) return
  tilt = clamp(event.gamma / 50, -1, 1)
}

function onMotion(event: DeviceMotionEvent) {
  const acceleration = event.acceleration
  const withGravity = event.accelerationIncludingGravity
  if (withGravity?.x !== null && withGravity?.x !== undefined) {
    gust = clamp(withGravity.x * 5, -110, 110)
    if (!event.acceleration) tilt = clamp(-withGravity.x / 9.8, -1, 1)
  }
  const x = acceleration?.x ?? 0
  const y = acceleration?.y ?? 0
  const z = acceleration?.z ?? 0
  const magnitude = Math.hypot(x, y, z)
  const jerk = Math.abs(magnitude - lastMotionMagnitude)
  lastMotionMagnitude = magnitude
  if (magnitude > 16 || jerk > 12) {
    shakeCharge = Math.min(1, shakeCharge + 0.22)
    kickSnow()
  }
}

async function enableSnowMotion() {
  const motion = DeviceMotionEvent as typeof DeviceMotionEvent & { requestPermission?: () => Promise<string> }
  const orientation = DeviceOrientationEvent as typeof DeviceOrientationEvent & { requestPermission?: () => Promise<string> }
  try { await motion.requestPermission?.() } catch { /* Motion permission is optional. */ }
  try { await orientation.requestPermission?.() } catch { /* Orientation permission is optional. */ }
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
  const dt = lastSnowTime ? Math.min(0.033, (now - lastSnowTime) / 1000) : 1 / 60
  lastSnowTime = now
  wind += ((tilt * 115 + gust) - wind) * Math.min(1, dt * 3.2)
  gust *= Math.pow(0.92, dt * 60)
  flowGround(dt)
  applyShake()
  drawGround(context)
  const seconds = now / 1000
  for (const flake of flakes) {
    flake.vy += (flake.speed - flake.vy) * Math.min(1, dt * 1.8)
    flake.vx += ((wind + Math.sin(seconds * 1.4 + flake.phase) * flake.sway) - flake.vx) * Math.min(1, dt * 2.2)
    flake.y += flake.vy * dt
    flake.x += flake.vx * dt
    flake.rotation += flake.spin * dt
    if (flake.x < -12) flake.x = width + 12
    if (flake.x > width + 12) flake.x = -12
    const floor = height - groundAt(flake.x) - flake.radius * 0.35
    if (flake.y >= floor) {
      addSnow(flake.x, flake.radius)
      Object.assign(flake, makeFlake(true))
    }
    drawFlake(context, flake)
  }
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
  window.addEventListener('devicemotion', onMotion)
  window.addEventListener('deviceorientation', onOrientation)
  window.addEventListener('pointerdown', enableSnowMotion, { once: true })
  frame = requestAnimationFrame(tickSnow)
})

onBeforeUnmount(() => {
  cancelAnimationFrame(frame)
  window.removeEventListener('resize', resizeSnow)
  window.removeEventListener('devicemotion', onMotion)
  window.removeEventListener('deviceorientation', onOrientation)
  window.removeEventListener('pointerdown', enableSnowMotion)
})
</script>

<template>
  <canvas v-if="$route.path !== '/print-qr'" ref="snowCanvas" class="snow" aria-hidden="true"></canvas>
  <header v-if="$route.path !== '/display'" class="party-header">
    <div class="nav">
      <RouterLink to="/" class="brand"><Snowflake aria-hidden="true" :size="20" :stroke-width="2" /> {{ partyName }}</RouterLink>
      <nav aria-label="Party navigation">
        <RouterLink to="/stations" :class="{ 'nav-current': $route.meta.player || $route.path.startsWith('/station/') }">Games</RouterLink>
        <RouterLink to="/display">Scoreboard</RouterLink>
        <RouterLink to="/guestbook">Guestbook</RouterLink>
      </nav>
    </div>
  </header>
  <main :class="$route.path === '/display' ? 'projector' : 'page'">
    <RouterLink v-if="$route.meta.player || $route.path.startsWith('/station/')" class="back-link" to="/stations"><ArrowLeft aria-hidden="true" :size="18" :stroke-width="2" /> All games</RouterLink>
    <section v-if="$route.meta.player && !player" class="card stack">
      <h1>Join the party to play</h1>
      <p>Enter your name and we'll bring you right back to this game.</p>
      <RouterLink class="button" :to="{ path: '/', query: { next: $route.fullPath } }">Join the party</RouterLink>
    </section>
    <RouterView v-else :key="$route.path" />
  </main>
</template>
