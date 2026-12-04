import { createApp } from 'vue'
import { createRouter, createWebHistory } from 'vue-router'
import App from './App.vue'
import Join from './Join.vue'
import Stations from './Stations.vue'
import './style.css'

const router = createRouter({ history: createWebHistory(), routes: [
  { path: '/', component: Join },
  { path: '/stations', component: Stations },
  { path: '/station/:slug', component: Stations },
  { path: '/selfie', redirect: '/guestbook' },
  { path: '/cookie', component: () => import('./Cookie.vue'), meta: { player: true } },
  { path: '/eggnog', component: () => import('./Eggnog.vue'), meta: { player: true } },
  { path: '/ornament', component: () => import('./Ornament.vue'), meta: { player: true } },
  { path: '/launch', component: () => import('./Launch.vue'), meta: { player: true } },
  { path: '/rooftop', component: () => import('./Rooftop.vue'), meta: { player: true } },
  { path: '/nes', component: () => import('./Nes.vue'), meta: { player: true } },
  { path: '/snowball', component: () => import('./Snowball.vue'), meta: { player: true } },
  { path: '/display', component: () => import('./Display.vue') },
  { path: '/screensaver', component: () => import('./Screensaver.vue') },
  { path: '/guestbook', component: () => import('./Guestbook.vue') },
  { path: '/admin', component: () => import('./Admin.vue') },
  { path: '/print-qr', component: () => import('./Print.vue') },
  { path: '/:pathMatch(.*)*', redirect: '/' },
], scrollBehavior: () => ({ top: 0 }) })

createApp(App).use(router).mount('#app')
