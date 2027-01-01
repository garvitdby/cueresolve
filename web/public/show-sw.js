// Lets show mode open without a network. Its scope is /show/, so the rest of the site never meets it.
// The page fills the cache (src/api/offline.ts), and only when someone saves a show. Until then everything comes from the network.
const shellCache = 'show-shell'

self.addEventListener('install', () => self.skipWaiting())
self.addEventListener('activate', (event) => event.waitUntil(self.clients.claim()))

self.addEventListener('fetch', (event) => {
  const { request } = event
  const { origin, pathname } = new URL(request.url)
  if (request.method !== 'GET' || origin !== self.location.origin) return
  // The saved one first, even with a network: one that hangs is worse than none. The page renews it for the next time.
  const key = request.mode === 'navigate' ? '/show/' : pathname.startsWith('/assets/') || pathname === '/favicon.svg' ? pathname : undefined
  if (!key) return
  event.respondWith(
    caches
      .open(shellCache)
      .then((cache) => cache.match(key))
      .catch(() => undefined)
      .then((saved) => saved ?? fetch(request)),
  )
})
