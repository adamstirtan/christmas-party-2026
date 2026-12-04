<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import * as THREE from 'three'
import { ArrowDown, ArrowUp, Candy, ChevronLeft, ChevronRight, Play, RotateCcw, Shield, Zap } from '@lucide/vue'
import { api, useAction, type Award, type RooftopHighScore } from './api'

type ObstacleType = 'chimney' | 'snowbank' | 'lights'
interface Obstacle { group: THREE.Group; lane: number; type: ObstacleType }
interface Pickup { group: THREE.Group; lane: number; type: 'candy' | 'present' | 'turbo' }

const stage = ref<HTMLDivElement>()
const mode = ref<'idle' | 'playing' | 'done'>('idle')
const distance = ref(0)
const candy = ref(0)
const presents = ref(0)
const shield = ref(false)
const boostUntil = ref(0)
const tickNow = ref(0)
const boostActive = computed(() => tickNow.value < boostUntil.value)
const boostFraction = computed(() => boostActive.value ? Math.max(0, Math.min(1, (boostUntil.value - tickNow.value) / 4000)) : 0)
const flash = ref('Swipe or use the buttons. Do not kiss a chimney.')
const result = ref<Award>()
const highScores = ref<RooftopHighScore[]>([])
const score = computed(() => Math.floor(distance.value) + candy.value * 10 + presents.value * 25)
const verdict = computed(() => score.value >= 1200 ? 'Rooftop royalty!' : score.value >= 700 ? 'Santa could use you on the route.' : score.value >= 300 ? 'Solid dash. The chimneys respect you.' : score.value > 0 ? 'The roof wins this round.' : 'Ready when you are.')
const { busy, error, run } = useAction()

const lanes = [-2.2, 0, 2.2]
let renderer: THREE.WebGLRenderer | undefined
let scene: THREE.Scene | undefined
let camera: THREE.PerspectiveCamera | undefined
let playerGroup: THREE.Group | undefined
let leftLeg: THREE.Group | undefined
let rightLeg: THREE.Group | undefined
let leftArm: THREE.Group | undefined
let rightArm: THREE.Group | undefined
let segments: THREE.Group[] = []
let obstacles: Obstacle[] = []
let pickups: Pickup[] = []
let frame = 0
let last = 0
let runTime = 0
let speed = 12
let lane = 1
let playerX = 0
let playerY = 0
let vy = 0
let duckUntil = 0
let invulnerableUntil = 0
let spawnIn = 24
let presentIn = 180
let turboIn = 500
let resizeObserver: ResizeObserver | undefined
let pointerStart: { x: number; y: number } | undefined
let audio: AudioContext | undefined

function mat(color: number) { return new THREE.MeshStandardMaterial({ color, roughness: 0.75, metalness: 0.05 }) }
function box(w: number, h: number, d: number, color: number, x = 0, y = 0, z = 0) {
  const mesh = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), mat(color))
  mesh.position.set(x, y, z)
  return mesh
}
function sphere(r: number, color: number, x = 0, y = 0, z = 0) {
  const mesh = new THREE.Mesh(new THREE.SphereGeometry(r, 18, 12), mat(color))
  mesh.position.set(x, y, z)
  return mesh
}

async function loadHighScores() {
  try { highScores.value = await api<RooftopHighScore[]>('rooftop-high-scores') } catch { highScores.value = [] }
}

function save() {
  return run(async () => { result.value = await api<Award>('attempts', { slug: 'rooftop', score: score.value }); await loadHighScores() })
}

function sound(kind: 'jump' | 'collect' | 'shield' | 'crash') {
  try {
    audio ??= new AudioContext()
    if (audio.state === 'suspended') void audio.resume()
    const now = audio.currentTime
    const tone = (from: number, to: number, duration: number, type: OscillatorType, volume: number) => {
      const osc = audio!.createOscillator()
      const gain = audio!.createGain()
      osc.type = type
      osc.frequency.setValueAtTime(from, now)
      osc.frequency.exponentialRampToValueAtTime(Math.max(30, to), now + duration)
      gain.gain.setValueAtTime(volume, now)
      gain.gain.exponentialRampToValueAtTime(0.001, now + duration)
      osc.connect(gain).connect(audio!.destination)
      osc.start(now)
      osc.stop(now + duration)
    }
    if (kind === 'jump') tone(260, 620, 0.16, 'sine', 0.08)
    else if (kind === 'collect') tone(880, 1320, 0.1, 'triangle', 0.07)
    else if (kind === 'shield') { tone(520, 880, 0.14, 'triangle', 0.08); tone(1040, 1040, 0.1, 'sine', 0.05) }
    else tone(180, 45, 0.3, 'sawtooth', 0.12)
  } catch { /* Sound is optional. */ }
}

function makeSegment(z: number) {
  const group = new THREE.Group()
  group.position.z = z
  group.add(box(9, 0.4, 10, 0x5b2d2d, 0, -0.22, 0))
  group.add(box(9, 0.12, 10, 0xefffff, 0, 0.02, 0))
  for (const x of [-1.1, 1.1]) group.add(box(0.08, 0.04, 10, 0xffd681, x, 0.1, 0))
  for (const side of [-1, 1]) {
    const house = new THREE.Group()
    house.position.set(side * 7.2, 0, (Math.random() - 0.5) * 5)
    house.add(box(3.4, 2.2, 3, side < 0 ? 0x315a7d : 0x6d4c41, 0, 0.8, 0))
    const roof = new THREE.Mesh(new THREE.ConeGeometry(2.6, 1.4, 4), mat(0x8d2f2f))
    roof.position.y = 2.55
    roof.rotation.y = Math.PI / 4
    house.add(roof)
    house.add(box(0.7, 0.7, 0.08, 0xffd681, -0.7, 0.9, side < 0 ? 1.54 : -1.54))
    house.add(box(0.7, 0.7, 0.08, 0xffd681, 0.7, 0.9, side < 0 ? 1.54 : -1.54))
    group.add(house)
    const tree = new THREE.Group()
    tree.position.set(side * 5.4, 0, (Math.random() - 0.5) * 8)
    tree.add(box(0.25, 0.7, 0.25, 0x5d4037, 0, 0.35, 0))
    const cone = new THREE.Mesh(new THREE.ConeGeometry(0.9, 2.2, 10), mat(0x1f6b4a))
    cone.position.y = 1.6
    tree.add(cone)
    group.add(tree)
  }
  return group
}

function makePlayer() {
  const group = new THREE.Group()
  const body = box(0.62, 0.78, 0.36, 0x1f8a5b, 0, 0.98, 0)
  const head = sphere(0.31, 0xffc9a3, 0, 1.62, 0)
  const hat = new THREE.Mesh(new THREE.ConeGeometry(0.36, 0.55, 16), mat(0xd62828))
  hat.position.y = 1.98
  const brim = new THREE.Mesh(new THREE.CylinderGeometry(0.37, 0.39, 0.12, 16), mat(0xffffff))
  brim.position.y = 1.78
  const pom = sphere(0.11, 0xffffff, 0, 2.28, 0)
  const scarf = box(0.68, 0.16, 0.42, 0xffd681, 0, 1.38, 0)
  const belt = box(0.66, 0.12, 0.4, 0x3e2723, 0, 0.78, 0)
  leftLeg = new THREE.Group(); rightLeg = new THREE.Group(); leftArm = new THREE.Group(); rightArm = new THREE.Group()
  leftLeg.position.set(-0.18, 0.62, 0); rightLeg.position.set(0.18, 0.62, 0)
  leftArm.position.set(-0.38, 1.28, 0); rightArm.position.set(0.38, 1.28, 0)
  leftLeg.add(box(0.18, 0.62, 0.2, 0x263238, 0, -0.3, 0)); rightLeg.add(box(0.18, 0.62, 0.2, 0x263238, 0, -0.3, 0))
  leftArm.add(box(0.15, 0.58, 0.16, 0x1f8a5b, 0, -0.26, 0)); rightArm.add(box(0.15, 0.58, 0.16, 0x1f8a5b, 0, -0.26, 0))
  group.add(body, head, hat, brim, pom, scarf, belt, leftLeg, rightLeg, leftArm, rightArm)
  return group
}

function makeObstacle(type: ObstacleType, laneIndex: number, z: number): Obstacle {
  const group = new THREE.Group()
  group.userData.runObject = true
  group.position.set(lanes[laneIndex], 0, z)
  if (type === 'chimney') {
    group.add(box(1.25, 1.9, 1.25, 0x9c3d2e, 0, 0.95, 0))
    group.add(box(1.45, 0.22, 1.45, 0xefffff, 0, 1.98, 0))
    group.add(sphere(0.28, 0xdfeeea, 0.2, 2.35, 0))
    group.add(sphere(0.36, 0xdfeeea, -0.15, 2.65, 0))
  } else if (type === 'snowbank') {
    const bank = sphere(0.85, 0xefffff, 0, 0.22, 0)
    bank.scale.set(1.25, 0.55, 0.75)
    const top = sphere(0.5, 0xffffff, -0.25, 0.48, 0)
    top.scale.set(1.1, 0.5, 0.7)
    group.add(bank, top)
  } else {
    group.add(box(0.12, 1.35, 0.12, 0x5d4037, -0.9, 0.68, 0))
    group.add(box(0.12, 1.35, 0.12, 0x5d4037, 0.9, 0.68, 0))
    group.add(box(1.95, 0.12, 0.12, 0x2f2f2f, 0, 1.32, 0))
    const colors = [0xffd681, 0xff8fab, 0x8ce8c3, 0x9fd8ff]
    for (let i = 0; i < 5; i++) group.add(sphere(0.11, colors[i % colors.length], -0.72 + i * 0.36, 1.18, 0))
  }
  scene?.add(group)
  return { group, lane: laneIndex, type }
}

function makePickup(type: Pickup['type'], laneIndex: number, z: number): Pickup {
  const group = new THREE.Group()
  group.userData.runObject = true
  group.position.set(lanes[laneIndex], type === 'present' ? 0.55 : type === 'turbo' ? 0.85 : 0.75, z)
  if (type === 'turbo') {
    const disc = new THREE.Mesh(new THREE.CylinderGeometry(0.42, 0.42, 0.14, 18), mat(0xffffff))
    disc.rotation.x = Math.PI / 2
    group.add(disc)
    for (let i = 0; i < 4; i++) {
      const spoke = box(0.72, 0.13, 0.16, 0xd62828)
      spoke.rotation.z = i * Math.PI / 4
      group.add(spoke)
    }
    group.add(sphere(0.13, 0xffd681, 0, 0, 0.1))
  } else if (type === 'present') {
    group.add(box(0.62, 0.5, 0.62, 0xd62828))
    group.add(box(0.68, 0.12, 0.68, 0xffd681, 0, 0.28, 0))
    group.add(box(0.14, 0.56, 0.68, 0xffd681))
  } else {
    const cane = new THREE.Mesh(new THREE.CylinderGeometry(0.09, 0.09, 0.65, 10), mat(0xffffff))
    cane.rotation.z = 0.35
    const hook = new THREE.Mesh(new THREE.TorusGeometry(0.16, 0.07, 8, 14, Math.PI), mat(0xd62828))
    hook.position.set(0.12, 0.34, 0)
    hook.rotation.z = -0.5
    const stripe = box(0.2, 0.08, 0.2, 0xd62828, -0.08, 0.05, 0)
    group.add(cane, hook, stripe)
  }
  scene?.add(group)
  return { group, lane: laneIndex, type }
}

function spawnPattern() {
  const z = -92
  const safeLane = Math.floor(Math.random() * 3)
  const obstacleLanes = [0, 1, 2].filter(index => index !== safeLane)
  const count = Math.random() < Math.min(0.78, 0.45 + distance.value / 4000) ? 2 : 1
  const types: ObstacleType[] = ['chimney', 'snowbank', 'lights']
  for (let i = 0; i < count; i++) {
    const laneIndex = obstacleLanes.splice(Math.floor(Math.random() * obstacleLanes.length), 1)[0]
    obstacles.push(makeObstacle(types[Math.floor(Math.random() * types.length)], laneIndex, z - i * 1.5))
  }
  if (Math.random() < 0.72) {
    for (let i = 0; i < 3; i++) pickups.push(makePickup('candy', safeLane, z + 3 + i * 2.2))
  }
  if (distance.value > presentIn) {
    pickups.push(makePickup('present', safeLane, z - 5))
    presentIn += 220 + Math.random() * 120
  }
  if (distance.value > turboIn) {
    pickups.push(makePickup('turbo', Math.floor(Math.random() * 3), z - 9))
    turboIn += 450 + Math.random() * 250
  }
}

function clearRunObjects() {
  for (const obstacle of obstacles) scene?.remove(obstacle.group)
  for (const pickup of pickups) scene?.remove(pickup.group)
  if (scene) {
    for (const child of [...scene.children]) {
      if (child.userData.runObject) scene.remove(child)
    }
  }
  obstacles = []
  pickups = []
}

function crash() {
  mode.value = 'done'
  flash.value = 'Crash! The rooftop wins.'
  sound('crash')
  if (score.value > 0) void save()
}

function start() {
  clearRunObjects()
  distance.value = 0
  candy.value = 0
  presents.value = 0
  shield.value = false
  result.value = undefined
  error.value = ''
  flash.value = 'Dash! Jump snowbanks, duck lights, dodge chimneys.'
  lane = 1
  playerX = 0
  playerY = 0
  vy = 0
  speed = 14
  spawnIn = 20
  presentIn = 180
  turboIn = 500
  boostUntil.value = 0
  duckUntil = 0
  invulnerableUntil = 0
  mode.value = 'playing'
}

function move(direction: -1 | 1) {
  if (mode.value !== 'playing') return
  lane = Math.max(0, Math.min(2, lane + direction))
}

function jump() {
  if (mode.value !== 'playing') return
  if (playerY <= 0.01) { vy = 9.2; sound('jump') }
}

function duck() {
  if (mode.value !== 'playing') return
  duckUntil = performance.now() + 480
  if (playerY > 0.05) vy = Math.min(vy, -13)
}

function onKeydown(event: KeyboardEvent) {
  if (event.key === 'ArrowLeft' || event.key === 'a') move(-1)
  else if (event.key === 'ArrowRight' || event.key === 'd') move(1)
  else if (event.key === 'ArrowUp' || event.key === 'w' || event.key === ' ') { event.preventDefault(); jump() }
  else if (event.key === 'ArrowDown' || event.key === 's') duck()
}

function onPointerDown(event: PointerEvent) { pointerStart = { x: event.clientX, y: event.clientY } }
function onPointerUp(event: PointerEvent) {
  if (!pointerStart) return
  const dx = event.clientX - pointerStart.x
  const dy = event.clientY - pointerStart.y
  pointerStart = undefined
  if (Math.max(Math.abs(dx), Math.abs(dy)) < 24) return
  if (Math.abs(dx) > Math.abs(dy)) move(dx > 0 ? 1 : -1)
  else if (dy < 0) jump()
  else duck()
}

function update(dt: number, now: number) {
  if (!playerGroup) return
  const playing = mode.value === 'playing'
  const worldSpeed = playing ? speed : 2.5
  runTime += dt * (playing ? 1 : 0.25)
  for (const segment of segments) {
    segment.position.z += worldSpeed * dt
    if (segment.position.z > 15) segment.position.z -= 130
  }
  tickNow.value = now
  if (playing) {
    speed = Math.min(38, 14 + distance.value * 0.0096) + (now < boostUntil.value ? 8 : 0)
    distance.value += speed * dt * 1.25
    spawnIn -= speed * dt
    if (spawnIn <= 0) { spawnPattern(); spawnIn = Math.max(11, 17 - distance.value / 300) + Math.random() * 6 }
    playerX += (lanes[lane] - playerX) * Math.min(1, dt * 12)
    vy -= 24 * dt
    playerY = Math.max(0, playerY + vy * dt)
    if (playerY === 0 && vy < 0) vy = 0
    for (const obstacle of obstacles) obstacle.group.position.z += speed * dt
    for (const pickup of pickups) { pickup.group.position.z += speed * dt; pickup.group.rotation.y += dt * 3 }
    obstacles = obstacles.filter(obstacle => {
      const z = obstacle.group.position.z
      if (z > 8) { scene?.remove(obstacle.group); return false }
      if (Math.abs(z) < 0.75 && obstacle.lane === lane && now > invulnerableUntil) {
        const ducking = now < duckUntil
        const hit = obstacle.type === 'snowbank' ? playerY < 0.72 : obstacle.type === 'lights' ? !ducking && playerY < 1.25 : playerY < 2.05
        if (hit) {
          if (shield.value) {
            shield.value = false
            invulnerableUntil = now + 1000
            flash.value = 'Shield saved you!'
            sound('shield')
            scene?.remove(obstacle.group)
            return false
          }
          scene?.remove(obstacle.group)
          crash()
          return false
        }
      }
      return true
    })
    pickups = pickups.filter(pickup => {
      const z = pickup.group.position.z
      if (z > 8) { scene?.remove(pickup.group); return false }
      if (Math.abs(z) < 0.85 && pickup.lane === lane && playerY < 1.7) {
        if (pickup.type === 'present') { shield.value = true; presents.value++; flash.value = 'Present shield ready!'; sound('shield') }
        else if (pickup.type === 'turbo') { boostUntil.value = now + 4000; flash.value = 'Peppermint turbo! Hold on.'; sound('shield') }
        else { candy.value++; sound('collect') }
        scene?.remove(pickup.group)
        return false
      }
      return true
    })
  }
  const ducking = now < duckUntil
  playerGroup.position.set(playerX, playerY, 0)
  playerGroup.scale.y = ducking ? 0.68 : 1
  playerGroup.rotation.z = (lanes[lane] - playerX) * -0.08
  const swing = Math.sin(runTime * 13) * (playerY > 0.05 ? 0.25 : 0.75)
  if (leftLeg) leftLeg.rotation.x = swing
  if (rightLeg) rightLeg.rotation.x = -swing
  if (leftArm) leftArm.rotation.x = -swing
  if (rightArm) rightArm.rotation.x = swing
  if (camera) {
    camera.position.x += (playerX * 0.45 - camera.position.x) * Math.min(1, dt * 5)
    camera.lookAt(playerX * 0.55, 1.1, -8)
  }
}

function tick(now: number) {
  const dt = Math.min(0.04, (now - last) / 1000 || 0)
  last = now
  update(dt, now)
  if (renderer && scene && camera) renderer.render(scene, camera)
  frame = requestAnimationFrame(tick)
}

function resize() {
  if (!stage.value || !renderer || !camera) return
  const width = stage.value.clientWidth
  const height = stage.value.clientHeight
  renderer.setSize(width, height, false)
  camera.aspect = width / Math.max(1, height)
  camera.updateProjectionMatrix()
}

onMounted(() => {
  if (!stage.value) return
  scene = new THREE.Scene()
  scene.background = new THREE.Color(0x0b1f2a)
  scene.fog = new THREE.Fog(0x0b1f2a, 35, 115)
  camera = new THREE.PerspectiveCamera(58, 1, 0.1, 180)
  camera.position.set(0, 4.4, 7.5)
  renderer = new THREE.WebGLRenderer({ antialias: true })
  renderer.setPixelRatio(Math.min(2, window.devicePixelRatio || 1))
  stage.value.appendChild(renderer.domElement)
  scene.add(new THREE.HemisphereLight(0xdff6ff, 0x1d3327, 2.2))
  const moon = new THREE.DirectionalLight(0xffffff, 2.4)
  moon.position.set(-4, 8, 4)
  scene.add(moon)
  const moonBall = sphere(2.2, 0xfff7df, -18, 16, -70)
  scene.add(moonBall)
  segments = Array.from({ length: 13 }, (_, index) => makeSegment(5 - index * 10))
  segments.forEach(segment => scene?.add(segment))
  playerGroup = makePlayer()
  scene.add(playerGroup)
  resizeObserver = new ResizeObserver(resize)
  resizeObserver.observe(stage.value)
  resize()
  window.addEventListener('keydown', onKeydown)
  last = performance.now()
  frame = requestAnimationFrame(tick)
  void loadHighScores()
})

onBeforeUnmount(() => {
  cancelAnimationFrame(frame)
  window.removeEventListener('keydown', onKeydown)
  resizeObserver?.disconnect()
  scene?.traverse(object => {
    if (object instanceof THREE.Mesh) {
      object.geometry.dispose()
      const material = object.material
      if (Array.isArray(material)) material.forEach(entry => entry.dispose())
      else material.dispose()
    }
  })
  renderer?.dispose()
  renderer?.domElement.remove()
  if (audio) void audio.close().catch(() => undefined)
})
</script>

<template>
  <section class="card stack">
    <p class="eyebrow">Station · 3D endless runner</p>
    <h1>Santa’s Rooftop Dash</h1>
    <p>Sprint across the rooftops. Switch lanes to dodge chimneys, jump snowbanks, duck under lights, and grab candy canes. Presents give you a one-crash shield.</p>

    <div class="rooftop-wrap">
      <div ref="stage" class="rooftop-stage" role="img" aria-label="3D rooftop endless runner game" @pointerdown="onPointerDown" @pointerup="onPointerUp"></div>
      <div class="rooftop-status" aria-label="Run status">
        <div class="rooftop-plate rooftop-plate--score"><span>Score</span><strong>{{ score.toLocaleString() }}</strong></div>
        <div class="rooftop-plate rooftop-plate--distance"><span>Distance</span><strong>{{ Math.floor(distance) }}m</strong></div>
        <div class="rooftop-chips">
          <span class="rooftop-chip"><Candy aria-hidden="true" :size="18" :stroke-width="2" /> {{ candy }}</span>
          <span :class="['rooftop-chip', shield ? 'rooftop-chip--on' : 'rooftop-chip--off']"><Shield aria-hidden="true" :size="18" :stroke-width="2" /> {{ shield ? 'Shield' : 'No shield' }}</span>
          <span v-if="boostActive" class="rooftop-chip rooftop-chip--boost"><Zap aria-hidden="true" :size="18" :stroke-width="2" /> Turbo <span class="rooftop-boost-bar"><span :style="{ width: `${boostFraction * 100}%` }"></span></span></span>
        </div>
        <p class="rooftop-flash" role="status">{{ flash }}</p>
      </div>
      <div v-if="mode === 'done'" class="rooftop-modal" role="dialog" aria-modal="true" aria-labelledby="rooftop-result-title">
        <div class="rooftop-modal-panel stack">
          <h2 id="rooftop-result-title">{{ verdict }}</h2>
          <p class="rooftop-final-score">{{ score }}</p>
          <p>{{ Math.floor(distance) }}m · {{ candy }} candy canes</p>
          <p v-if="busy">Saving your score…</p>
          <p v-else-if="result">{{ `+${result.added} points! ${result.unchanged ? 'Personal best' : 'New personal best'}: ${result.score}.` }}</p>
          <p v-if="error" role="alert" class="error">{{ error }}</p>
          <div class="actions rooftop-modal-actions">
            <button :disabled="busy" @click="start"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Dash again</button>
            <button v-if="error" class="secondary" :disabled="busy" @click="save"><RotateCcw aria-hidden="true" :size="20" :stroke-width="2" /> Retry saving score</button>
          </div>
        </div>
      </div>
    </div>

    <div v-if="mode === 'playing'" class="rooftop-controls">
      <button type="button" @pointerdown.prevent="move(-1)"><ChevronLeft aria-hidden="true" :size="18" :stroke-width="2" /> Left</button>
      <button type="button" @pointerdown.prevent="jump"><ArrowUp aria-hidden="true" :size="18" :stroke-width="2" /> Jump</button>
      <button type="button" @pointerdown.prevent="duck"><ArrowDown aria-hidden="true" :size="18" :stroke-width="2" /> Duck</button>
      <button type="button" @pointerdown.prevent="move(1)"><ChevronRight aria-hidden="true" :size="18" :stroke-width="2" /> Right</button>
    </div>

    <section class="cookie-high-scores" aria-label="Rooftop Dash high scores">
      <h2>High scores</h2>
      <ol v-if="highScores.length" class="arcade-scores">
        <li v-for="(entry, index) in highScores.slice(0, 10)" :key="`${entry.name}-${entry.score}`"><span class="arcade-rank">{{ String(index + 1).padStart(2, '0') }}</span><strong>{{ entry.name }}</strong><span class="arcade-score">{{ entry.score.toLocaleString() }}</span></li>
      </ol>
      <p v-else>No high scores yet.</p>
    </section>

    <div v-if="mode === 'idle'" class="actions">
      <button :disabled="busy" @click="start"><Play aria-hidden="true" :size="20" :stroke-width="2" /> Start dash</button>
    </div>
  </section>
</template>
