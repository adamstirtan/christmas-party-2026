<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import Matter from 'matter-js'
import { api, useAction, type Award } from './api'
import GameStation from './GameStation.vue'

const W = 960
const H = 540
const GROUND = 500
const ANCHOR = { x: 140, y: 408 }

const canvas = ref<HTMLCanvasElement>()
const mode = ref<'idle' | 'playing' | 'done'>('idle')
const score = ref(0)
const ballsLeft = ref(3)
const targetsLeft = ref(4)
const message = ref('Drag the snowball back, aim, and let go.')
const result = ref<Award>()
const verdict = computed(() => score.value >= 40000 ? 'Snowball legend!' : score.value >= 25000 ? 'The elves fear you.' : score.value >= 12000 ? 'A very respectable barrage.' : score.value > 0 ? 'The fortress mostly survived.' : 'Ready when you are.')
const { busy, error, run } = useAction()

type Kind = 'ice' | 'wood' | 'stone' | 'target' | 'gift' | 'ball'
interface BodyData { kind: Kind; hp: number; maxHp: number; points: number; sprite?: string; dead?: boolean }

let engine: Matter.Engine | undefined
let frame = 0
let ball: Matter.Body | undefined
let dragging = false
let dragPos = { ...ANCHOR }
let launchedAt = 0
let settleSince = 0
let finished = false
let audio: AudioContext | undefined
const particles: { x: number; y: number; vx: number; vy: number; life: number; color: string; size: number }[] = []
const floaters: { x: number; y: number; text: string; life: number }[] = []
const sprites: Record<string, HTMLImageElement> = {}
const stars = Array.from({ length: 170 }, (_, i) => {
  const seed = Math.sin(i * 127.1 + 311.7) * 43758.5453
  const seed2 = Math.sin(i * 269.5 + 183.3) * 28001.8384
  return { x: (seed - Math.floor(seed)) * W, y: (seed2 - Math.floor(seed2)) * (GROUND - 30), r: 0.8 + ((i * 37) % 10) / 6 }
})
for (const name of ['toss-snowman', 'toss-elf', 'toss-slingshot', 'toss-gift']) {
  const image = new Image()
  image.src = `/${name}.png`
  sprites[name] = image
}

function data(body: Matter.Body): BodyData { return body.plugin.toss as BodyData }
function save() {
  return run(async () => { result.value = await api<Award>('attempts', { slug: 'toss', score: score.value }) })
}
function sound(kind: 'launch' | 'hit' | 'break' | 'boom' | 'win') {
  try {
    audio ??= new AudioContext()
    if (audio.state === 'suspended') void audio.resume()
    const now = audio.currentTime
    const tone = (from: number, to: number, duration: number, type: OscillatorType, gainValue: number) => {
      const osc = audio!.createOscillator()
      const gain = audio!.createGain()
      osc.type = type
      osc.frequency.setValueAtTime(from, now)
      osc.frequency.exponentialRampToValueAtTime(Math.max(30, to), now + duration)
      gain.gain.setValueAtTime(gainValue, now)
      gain.gain.exponentialRampToValueAtTime(0.001, now + duration)
      osc.connect(gain).connect(audio!.destination)
      osc.start(now)
      osc.stop(now + duration)
    }
    if (kind === 'launch') tone(300, 900, 0.18, 'sine', 0.07)
    else if (kind === 'hit') tone(160, 70, 0.1, 'triangle', 0.08)
    else if (kind === 'break') tone(700, 180, 0.16, 'square', 0.05)
    else if (kind === 'boom') tone(120, 35, 0.45, 'sawtooth', 0.16)
    else { tone(660, 660, 0.14, 'triangle', 0.08); tone(880, 880, 0.2, 'triangle', 0.08) }
  } catch { /* Sound is optional. */ }
}

function addBlock(kind: Kind, x: number, y: number, w: number, h: number, angle = 0) {
  const hp = kind === 'ice' ? 14 : kind === 'wood' ? 26 : 55
  const points = kind === 'ice' ? 300 : kind === 'wood' ? 500 : 800
  const body = Matter.Bodies.rectangle(x, y, w, h, {
    angle, friction: 0.75, frictionStatic: 1.1, restitution: 0.02,
    density: kind === 'stone' ? 0.0022 : kind === 'wood' ? 0.0014 : 0.001,
    chamfer: { radius: Math.min(5, h / 3) },
  })
  body.plugin.toss = { kind, hp, maxHp: hp, points } satisfies BodyData
  Matter.Composite.add(engine!.world, body)
  return body
}
function addTarget(sprite: string, x: number, y: number, r = 27) {
  const body = Matter.Bodies.circle(x, y, r, { friction: 0.6, restitution: 0.05, density: 0.0011 })
  body.plugin.toss = { kind: 'target', hp: 16, maxHp: 16, points: 5000, sprite } satisfies BodyData
  Matter.Composite.add(engine!.world, body)
  return body
}
function addGift(x: number, y: number) {
  const body = Matter.Bodies.rectangle(x, y, 42, 42, { friction: 0.7, density: 0.0012, chamfer: { radius: 5 } })
  body.plugin.toss = { kind: 'gift', hp: 7, maxHp: 7, points: 1000, sprite: 'toss-gift' } satisfies BodyData
  Matter.Composite.add(engine!.world, body)
  return body
}

function buildLevel() {
  if (engine) Matter.Engine.clear(engine)
  engine = Matter.Engine.create({ enableSleeping: true })
  engine.gravity.y = 1
  const ground = Matter.Bodies.rectangle(W / 2, GROUND + 25, W * 2, 50, { isStatic: true, friction: 0.95 })
  ground.plugin.toss = { kind: 'stone', hp: 99999, maxHp: 99999, points: 0 } satisfies BodyData
  Matter.Composite.add(engine.world, ground)

  // Left tower: ice and wood around an explosive gift, elf on top.
  addBlock('ice', 585, GROUND - 45, 18, 90)
  addBlock('ice', 665, GROUND - 45, 18, 90)
  addBlock('wood', 625, GROUND - 99, 130, 16)
  addBlock('wood', 600, GROUND - 145, 16, 76)
  addBlock('wood', 650, GROUND - 145, 16, 76)
  addBlock('ice', 625, GROUND - 191, 110, 16)
  addGift(625, GROUND - 21)
  addBlock('ice', 625, GROUND - 211, 44, 24)
  addTarget('toss-elf', 625, GROUND - 249, 26)
  addBlock('wood', 540, GROUND - 8, 84, 16)

  // Right fortress: stone base, ice upper works, snowman and elf inside.
  addBlock('stone', 760, GROUND - 55, 20, 110)
  addBlock('stone', 890, GROUND - 55, 20, 110)
  addBlock('stone', 825, GROUND - 119, 170, 18)
  addBlock('ice', 782, GROUND - 165, 16, 74)
  addBlock('ice', 868, GROUND - 165, 16, 74)
  addBlock('wood', 825, GROUND - 210, 140, 16)
  addBlock('ice', 825, GROUND - 232, 44, 30)
  addTarget('toss-snowman', 825, GROUND - 34, 30)
  addTarget('toss-elf', 825, GROUND - 272, 25)
  addGift(825, GROUND - 149)
  addTarget('toss-snowman', 930, GROUND - 30, 29)

  Matter.Events.on(engine, 'collisionStart', event => {
    if (mode.value !== 'playing') return
    for (const pair of event.pairs) {
      const a = pair.bodyA
      const b = pair.bodyB
      const speed = Math.hypot(a.velocity.x - b.velocity.x, a.velocity.y - b.velocity.y)
      if (speed < 2.2) continue
      damage(a, speed, b)
      damage(b, speed, a)
      if (speed > 5) sound('hit')
    }
  })
  for (const body of Matter.Composite.allBodies(engine.world)) {
    if (!body.isStatic) Matter.Sleeping.set(body, true)
  }
  targetsLeft.value = 4
  loadBall()
}

function burst(x: number, y: number, color: string, count = 18, power = 4) {
  for (let i = 0; i < count; i++) {
    const angle = Math.random() * Math.PI * 2
    const speed = (0.4 + Math.random()) * power
    particles.push({ x, y, vx: Math.cos(angle) * speed, vy: Math.sin(angle) * speed - 1.5, life: 1, color, size: 2 + Math.random() * 4 })
  }
}
function addScore(points: number, x: number, y: number) {
  score.value += points
  floaters.push({ x, y, text: `+${points.toLocaleString()}`, life: 1 })
}
function explode(body: Matter.Body) {
  const { x, y } = body.position
  burst(x, y, '#ffb35c', 42, 7)
  burst(x, y, '#ff6b6b', 24, 5)
  sound('boom')
  for (const other of Matter.Composite.allBodies(engine!.world)) {
    if (other === body || other.isStatic) continue
    const dx = other.position.x - x
    const dy = other.position.y - y
    const distance = Math.hypot(dx, dy)
    if (distance > 150) continue
    const force = (1 - distance / 150) * 0.055 * other.mass
    Matter.Sleeping.set(other, false)
    Matter.Body.applyForce(other, other.position, { x: (dx / Math.max(1, distance)) * force, y: (dy / Math.max(1, distance)) * force - force * 0.55 })
    damage(other, (1 - distance / 150) * 26, body)
  }
}
function damage(body: Matter.Body, amount: number, _from: Matter.Body) {
  const info = body.plugin.toss as BodyData | undefined
  if (!info || info.dead || body.isStatic || info.kind === 'ball') return
  info.hp -= amount
  if (info.hp > 0) return
  info.dead = true
  const { x, y } = body.position
  Matter.Composite.remove(engine!.world, body)
  addScore(info.points, x, y - 18)
  if (info.kind === 'target') {
    targetsLeft.value = Math.max(0, targetsLeft.value - 1)
    burst(x, y, '#ffffff', 30, 5)
    burst(x, y, '#8ce8c3', 16, 4)
    sound('break')
  } else if (info.kind === 'gift') {
    explode(body)
  } else {
    burst(x, y, info.kind === 'ice' ? '#bfe9ff' : info.kind === 'wood' ? '#c98d54' : '#aeb8c2', 16, 3.5)
    sound('break')
  }
}

function loadBall() {
  if (ballsLeft.value <= 0) { ball = undefined; return }
  ball = Matter.Bodies.circle(ANCHOR.x, ANCHOR.y, 21, { friction: 0.55, frictionAir: 0.006, restitution: 0.32, density: 0.0032 })
  ball.plugin.toss = { kind: 'ball', hp: 999, maxHp: 999, points: 0 } satisfies BodyData
  Matter.Body.setStatic(ball, true)
  Matter.Composite.add(engine!.world, ball)
  dragPos = { ...ANCHOR }
  launchedAt = 0
  message.value = ballsLeft.value === 3 ? 'Drag the snowball back, aim, and let go.' : `${ballsLeft.value} snowball${ballsLeft.value === 1 ? '' : 's'} left. Make it count.`
}
function start() {
  score.value = 0
  ballsLeft.value = 3
  result.value = undefined
  error.value = ''
  finished = false
  particles.length = 0
  floaters.length = 0
  mode.value = 'playing'
  buildLevel()
}
function finish() {
  if (finished) return
  finished = true
  if (targetsLeft.value === 0 && ballsLeft.value > 0) {
    const bonus = ballsLeft.value * 10000
    addScore(bonus, W / 2, 180)
    message.value = `All targets down. Unused snowball bonus: ${bonus.toLocaleString()}.`
    sound('win')
  }
  mode.value = 'done'
  if (score.value > 0) void save()
}
function worldSettled() {
  if (!engine) return true
  return Matter.Composite.allBodies(engine.world).every(body => body.isStatic || body.isSleeping || body.speed < 0.45)
}
function update(now: number) {
  if (!engine) return
  Matter.Engine.update(engine, 1000 / 60)
  if (mode.value !== 'playing' || finished) return
  if (ball && launchedAt) {
    const slow = ball.speed < 0.7
    const out = ball.position.x > W + 60 || ball.position.y > H + 60 || ball.position.x < -60
    if (out || (now - launchedAt > 2600 && slow) || now - launchedAt > 7000) {
      Matter.Composite.remove(engine.world, ball)
      ball = undefined
      launchedAt = 0
      settleSince = now
    }
  }
  if (!ball && !launchedAt) {
    if (targetsLeft.value === 0) {
      if (now - settleSince > 1600) finish()
    } else if (ballsLeft.value > 0) {
      if (now - settleSince > 700) loadBall()
    } else if (worldSettled() || now - settleSince > 5000) {
      finish()
    }
  }
}

function pointerPos(event: PointerEvent) {
  const rect = canvas.value!.getBoundingClientRect()
  return { x: (event.clientX - rect.left) * W / rect.width, y: (event.clientY - rect.top) * H / rect.height }
}
function onPointerDown(event: PointerEvent) {
  if (mode.value !== 'playing' || !ball || launchedAt) return
  const pos = pointerPos(event)
  if (Math.hypot(pos.x - ball.position.x, pos.y - ball.position.y) > 85) return
  dragging = true
  canvas.value?.setPointerCapture(event.pointerId)
  onPointerMove(event)
}
function onPointerMove(event: PointerEvent) {
  if (!dragging || !ball) return
  const pos = pointerPos(event)
  const dx = pos.x - ANCHOR.x
  const dy = pos.y - ANCHOR.y
  const distance = Math.hypot(dx, dy)
  const max = 115
  dragPos = distance > max ? { x: ANCHOR.x + dx * max / distance, y: ANCHOR.y + dy * max / distance } : pos
  Matter.Body.setPosition(ball, dragPos)
}
function onPointerUp() {
  if (!dragging || !ball) return
  dragging = false
  const dx = ANCHOR.x - dragPos.x
  const dy = ANCHOR.y - dragPos.y
  if (Math.hypot(dx, dy) < 14) {
    dragPos = { ...ANCHOR }
    Matter.Body.setPosition(ball, dragPos)
    return
  }
  Matter.Body.setStatic(ball, false)
  Matter.Sleeping.set(ball, false)
  Matter.Body.setVelocity(ball, { x: dx * 0.21, y: dy * 0.21 })
  Matter.Body.setAngularVelocity(ball, dx * 0.0012)
  ballsLeft.value--
  launchedAt = performance.now()
  settleSince = launchedAt
  sound('launch')
  message.value = 'Away it goes.'
}

function drawBody(ctx: CanvasRenderingContext2D, body: Matter.Body) {
  const info = body.plugin.toss as BodyData | undefined
  if (!info || body.isStatic) return
  const { x, y } = body.position
  ctx.save()
  ctx.translate(x, y)
  ctx.rotate(body.angle)
  if (info.kind === 'ball') {
    const gradient = ctx.createRadialGradient(-7, -8, 3, 0, 0, 22)
    gradient.addColorStop(0, '#ffffff')
    gradient.addColorStop(1, '#b9d9ef')
    ctx.fillStyle = gradient
    ctx.beginPath(); ctx.arc(0, 0, 21, 0, Math.PI * 2); ctx.fill()
    ctx.strokeStyle = '#8fb8d8'; ctx.lineWidth = 2; ctx.stroke()
  } else if (info.kind === 'target' || info.kind === 'gift') {
    const image = sprites[info.sprite ?? '']
    const size = info.kind === 'gift' ? 58 : 74
    if (image?.complete && image.naturalWidth) ctx.drawImage(image, -size / 2, -size / 2 - 6, size, size * image.naturalHeight / image.naturalWidth)
  } else {
    const vertices = body.vertices
    ctx.beginPath()
    vertices.forEach((vertex, index) => {
      const px = vertex.x - x
      const py = vertex.y - y
      if (index === 0) ctx.moveTo(px, py); else ctx.lineTo(px, py)
    })
    ctx.closePath()
    ctx.fillStyle = info.kind === 'ice' ? '#a8dcf5' : info.kind === 'wood' ? '#9a6636' : '#7d8894'
    ctx.fill()
    ctx.strokeStyle = info.kind === 'ice' ? '#e6f7ff' : info.kind === 'wood' ? '#6d4423' : '#4d565f'
    ctx.lineWidth = 2
    ctx.stroke()
    const damageFraction = 1 - Math.max(0, info.hp) / info.maxHp
    if (damageFraction > 0.25) {
      ctx.strokeStyle = 'rgba(30,40,50,.55)'
      ctx.lineWidth = 1.5
      ctx.beginPath()
      ctx.moveTo(-8, -6); ctx.lineTo(0, 2); ctx.lineTo(7, -4)
      if (damageFraction > 0.6) { ctx.moveTo(0, 2); ctx.lineTo(-3, 10) }
      ctx.stroke()
    }
  }
  ctx.restore()
}
function draw() {
  const element = canvas.value
  const ctx = element?.getContext('2d')
  if (!element || !ctx) return
  const sky = ctx.createLinearGradient(0, 0, 0, H)
  sky.addColorStop(0, '#0b1d3a')
  sky.addColorStop(0.65, '#17405a')
  sky.addColorStop(1, '#1d5c46')
  ctx.fillStyle = sky
  ctx.fillRect(0, 0, W, H)
  ctx.fillStyle = 'rgba(255,255,255,.85)'
  for (const star of stars) { ctx.beginPath(); ctx.arc(star.x, star.y, star.r, 0, Math.PI * 2); ctx.fill() }
  ctx.fillStyle = '#dcefff'
  ctx.beginPath()
  ctx.moveTo(0, GROUND)
  ctx.quadraticCurveTo(220, GROUND - 42, 470, GROUND - 8)
  ctx.quadraticCurveTo(720, GROUND - 38, W, GROUND - 6)
  ctx.lineTo(W, H); ctx.lineTo(0, H); ctx.closePath(); ctx.fill()
  ctx.fillStyle = '#ffffff'
  ctx.fillRect(0, GROUND, W, H - GROUND)

  const sling = sprites['toss-slingshot']
  if (sling?.complete && sling.naturalWidth) ctx.drawImage(sling, ANCHOR.x - 42, ANCHOR.y - 58, 84, 120)
  if (ball && !launchedAt) {
    ctx.strokeStyle = '#4a2c17'
    ctx.lineWidth = 6
    ctx.beginPath(); ctx.moveTo(ANCHOR.x - 24, ANCHOR.y - 48); ctx.lineTo(ball.position.x, ball.position.y); ctx.stroke()
    ctx.beginPath(); ctx.moveTo(ANCHOR.x + 24, ANCHOR.y - 48); ctx.lineTo(ball.position.x, ball.position.y); ctx.stroke()
    if (dragging) {
      let vx = (ANCHOR.x - dragPos.x) * 0.21
      let vy = (ANCHOR.y - dragPos.y) * 0.21
      let px = dragPos.x
      let py = dragPos.y
      ctx.fillStyle = 'rgba(255,255,255,.9)'
      for (let step = 1; step <= 85; step++) {
        vx *= 1 - 0.006
        vy = vy * (1 - 0.006) + 0.001 * 16.666 * 16.666
        px += vx
        py += vy
        if (py > GROUND) break
        if (step % 5 === 0) { ctx.beginPath(); ctx.arc(px, py, Math.max(2, 4.5 - step * 0.025), 0, Math.PI * 2); ctx.fill() }
      }
    }
  }
  if (engine) for (const body of Matter.Composite.allBodies(engine.world)) drawBody(ctx, body)

  for (let i = particles.length - 1; i >= 0; i--) {
    const particle = particles[i]
    particle.x += particle.vx
    particle.y += particle.vy
    particle.vy += 0.16
    particle.life -= 0.022
    if (particle.life <= 0) { particles.splice(i, 1); continue }
    ctx.globalAlpha = particle.life
    ctx.fillStyle = particle.color
    ctx.beginPath(); ctx.arc(particle.x, particle.y, particle.size, 0, Math.PI * 2); ctx.fill()
  }
  ctx.globalAlpha = 1
  ctx.font = '900 22px system-ui, sans-serif'
  ctx.textAlign = 'center'
  for (let i = floaters.length - 1; i >= 0; i--) {
    const floater = floaters[i]
    floater.y -= 0.9
    floater.life -= 0.016
    if (floater.life <= 0) { floaters.splice(i, 1); continue }
    ctx.globalAlpha = floater.life
    ctx.fillStyle = '#ffd681'
    ctx.strokeStyle = 'rgba(32,21,11,.8)'
    ctx.lineWidth = 4
    ctx.strokeText(floater.text, floater.x, floater.y)
    ctx.fillText(floater.text, floater.x, floater.y)
  }
  ctx.globalAlpha = 1
}
function tick(now: number) {
  update(now)
  draw()
  frame = requestAnimationFrame(tick)
}
onMounted(() => {
  buildLevel()
  frame = requestAnimationFrame(tick)
})
onBeforeUnmount(() => {
  cancelAnimationFrame(frame)
  if (engine) Matter.Engine.clear(engine)
  if (audio) void audio.close().catch(() => undefined)
})
</script>

<template>
  <GameStation game="toss" title="Snowball Toss"
    description="Three snowballs, one fortress. Drag back on the slingshot, knock down every elf and snowman, and use the explosive gifts. Unused snowballs are worth 10,000 each."
    :idle="mode === 'idle'" :done="mode === 'done'" :busy="busy" :error="error" :award="result"
    :verdict="verdict" :score="score.toLocaleString()" score-label="points" @start="start" @retry="save">
    <div class="toss-wrap">
      <canvas ref="canvas" class="toss-canvas" :width="W" :height="H" role="img" aria-label="Snowball Toss slingshot game"
        @pointerdown="onPointerDown" @pointermove="onPointerMove" @pointerup="onPointerUp" @pointercancel="onPointerUp"></canvas>
      <div class="toss-hud" aria-label="Game status">
        <span>Score <strong>{{ score.toLocaleString() }}</strong></span>
        <span>Snowballs <strong>{{ ballsLeft + (ball && !launchedAt ? 0 : 0) }}</strong></span>
        <span>Targets <strong>{{ targetsLeft }}</strong></span>
      </div>
      <p role="status">{{ message }}</p>
    </div>
    <template #details>
      <p>{{ targetsLeft === 0 ? 'Every target down.' : `${targetsLeft} target${targetsLeft === 1 ? '' : 's'} left standing.` }}</p>
    </template>
  </GameStation>
</template>

<style scoped>
.toss-wrap { display: grid; gap: .65rem; }
.toss-canvas { width: 100%; height: auto; display: block; border-radius: .9rem; border: 1px solid var(--glass-border); touch-action: none; overscroll-behavior: contain; user-select: none; -webkit-user-select: none; }
.toss-hud { display: flex; flex-wrap: wrap; gap: .6rem 1.4rem; }
</style>
