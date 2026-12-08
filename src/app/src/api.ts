import { ref } from 'vue'

export interface Player { name: string; playerKey: string }
export interface Station { slug: string; name: string; type: string; points: number; active: boolean }
export interface Award { score: number; points: number; added: number; unchanged: boolean; candyCanes?: number; bonusCanes?: number; candyCaneAllowance?: number }
export interface MovieVoteMovie { slug: string; title: string; year: number; canes: number; myCanes: number }
export interface MovieVoteState { movies: MovieVoteMovie[]; allowance: number; bonusCanes: number; spent: number; remaining: number }
export interface MovieTop3 { slug: string; title: string; year: number; canes: number }
export interface Photo { id: string; name: string; image: string }
export interface GuestbookEntry { id: string; name: string; message: string; image: string; createdAt: string }
export interface LaunchHighScore { name: string; distance: number }
export interface CookieHighScore { name: string; score: number }
export interface OrnamentHighScore { name: string; score: number }
export interface RooftopHighScore { name: string; score: number }
export interface NesHighScore { name: string; score: number }
export interface SnowballHighScore { name: string; score: number }
export interface TetrisHighScore { name: string; score: number }
export interface EggnogHighScore { name: string; score: number }
export interface TossHighScore { name: string; score: number }
export type PersonalRow<T> = T & { isYou: boolean }
export type LeaderboardRow = PersonalRow<{ name: string; score: number; completed: number }>
export interface Board {
  leaderboard: LeaderboardRow[]
  events: { name: string; message: string; points: number; at: string }[]
  photos: Photo[]
  launchHighScores: PersonalRow<LaunchHighScore>[]
  cookieHighScores: PersonalRow<CookieHighScore>[]
  ornamentHighScores: PersonalRow<OrnamentHighScore>[]
  rooftopHighScores: PersonalRow<RooftopHighScore>[]
  nesHighScores: PersonalRow<NesHighScore>[]
  snowballHighScores: PersonalRow<SnowballHighScore>[]
  tetrisHighScores: PersonalRow<TetrisHighScore>[]
  eggnogHighScores: PersonalRow<EggnogHighScore>[]
  tossHighScores: PersonalRow<TossHighScore>[]
  movieTop3: MovieTop3[]
}

const stored = localStorage.getItem('circuit-player')
export const player = ref<Player | null>(stored ? JSON.parse(stored) : null)
export const playerPoints = ref<number>()
export const playerCandyCanes = ref<number>()
export const scoreRevision = ref(0)

export function updatePlayerPoints(rows: LeaderboardRow[]) {
  playerPoints.value = rows.find(row => row.isYou)?.score
}

export function updatePlayerCandyCanes(state: MovieVoteState) {
  // The nav counter shows candy canes left to spend.
  playerCandyCanes.value = state.remaining
}

export function setPlayer(value: Player | null) {
  playerPoints.value = undefined
  playerCandyCanes.value = undefined
  player.value = value
  if (value) localStorage.setItem('circuit-player', JSON.stringify(value))
  else localStorage.removeItem('circuit-player')
}

export class ApiRequestError extends Error {
  constructor(message: string, readonly status: number) { super(message) }
}

export async function request(path: string, body?: object, pin?: string, method = body ? 'POST' : 'GET') {
  const headers = new Headers()
  if (player.value) headers.set('X-Player-Key', player.value.playerKey)
  if (pin !== undefined) headers.set('X-Admin-Pin', pin)
  if (body) headers.set('Content-Type', 'application/json')
  const response = await fetch('/api/' + path, { method, headers, body: body && JSON.stringify(body), signal: AbortSignal.timeout(20_000) })
  if (!response.ok) {
    if (response.status === 401) setPlayer(null)
    const error = response.headers.get('content-type')?.includes('application/json') ? (await response.json()).error : null
    throw new ApiRequestError(error || `Request failed (${response.status}). Try again.`, response.status)
  }
  return response
}

export async function api<T>(path: string, body?: object, pin?: string, method?: string): Promise<T> {
  const session = player.value
  const result: T = await (await request(path, body, pin, method)).json()
  if (path === 'attempts' && body && player.value === session) scoreRevision.value++
  return result
}

export function message(error: unknown) { return error instanceof Error ? error.message : String(error) }

export function useAction() {
  const busy = ref(false)
  const error = ref('')
  async function run(work: () => Promise<void>) {
    if (busy.value) return
    busy.value = true
    error.value = ''
    try { await work() }
    catch (cause) { error.value = message(cause) }
    finally { busy.value = false }
  }
  return { busy, error, run }
}
