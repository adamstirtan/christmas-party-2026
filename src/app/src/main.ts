import { createApp, watch } from 'vue'
import { createRouter, createWebHistory } from 'vue-router'
import App from './App.vue'
import Join from './Join.vue'
import Stations from './Stations.vue'
import { player } from './api'
import './style.css'

const router = createRouter({ history: createWebHistory(), routes: [
  { path: '/', component: Join },
  { path: '/stations', component: Stations, meta: { requiresPlayer: true } },
  { path: '/station/:slug', component: Stations, meta: { requiresPlayer: true } },
  { path: '/hidden/:slug', redirect: () => ({ path: '/', query: {} }) },
  { path: '/selfie', redirect: '/guestbook' },
  { path: '/cookie', component: () => import('./Cookie.vue'), meta: { player: true, wideGame: true } },
  { path: '/eggnog', component: () => import('./Eggnog.vue'), meta: { player: true, wideGame: true } },
  { path: '/ornament', component: () => import('./Ornament.vue'), meta: { player: true, wideGame: true } },
  { path: '/launch', component: () => import('./Launch.vue'), meta: { player: true, wideGame: true } },
  { path: '/rooftop', component: () => import('./Rooftop.vue'), meta: { player: true, wideGame: true } },
  { path: '/nes', component: () => import('./Nes.vue'), meta: { player: true } },
  { path: '/snowball', component: () => import('./Snowball.vue'), meta: { player: true, wideGame: true } },
  { path: '/toss', component: () => import('./Toss.vue'), meta: { player: true, wideGame: true } },
  { path: '/tetris', component: () => import('./Tetris.vue'), meta: { player: true } },
  { path: '/display', component: () => import('./Display.vue'), meta: { requiresPlayer: true, backToGames: true } },
  { path: '/screensaver', component: () => import('./Screensaver.vue'), meta: { requiresPlayer: true } },
  { path: '/guestbook', component: () => import('./Guestbook.vue'), meta: { requiresPlayer: true, backToGames: true } },
  { path: '/movies', component: () => import('./Movies.vue'), meta: { requiresPlayer: true, backToGames: true } },
  { path: '/admin', component: () => import('./Admin.vue') },
  { path: '/:pathMatch(.*)*', redirect: '/' },
], scrollBehavior: () => ({ top: 0 }) })

function joinLocation(fullPath: string) {
  return { path: '/', query: { next: fullPath }, replace: true }
}

router.beforeEach(to => {
  if (!player.value && (to.meta.player || to.meta.requiresPlayer)) return joinLocation(to.fullPath)
})

watch(player, value => {
  const { meta, fullPath } = router.currentRoute.value
  if (!value && (meta.player || meta.requiresPlayer)) void router.replace(joinLocation(fullPath))
})

createApp(App).use(router).mount('#app')
