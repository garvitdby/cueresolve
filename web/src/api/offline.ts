import type { Show } from './show'

/** The page itself: its code, styles and fonts. Nothing personal. The service worker reads it. */
const shellCache = 'show-shell'
/** Scripts and cues. Deleted when signing out. */
const dataCache = 'show-data'
const shellKey = '/show/'
const ownerHeader = 'x-saved-by'

export interface SavedShow {
  /** Whoever saved it. Someone else who signs in on this device must not find it. */
  userId: string
  savedAt: string
  /** Older copies are opened by newer code, so what is in here may only ever be added to. */
  show: Show
}

/** Not in every browser, and never on a page without HTTPS. */
export const canSave = () => 'caches' in window && 'serviceWorker' in navigator

const dataKey = (organizationId: string, productionId: string) => `/show/${organizationId}/${productionId}/data`

/** Addresses in a page or a style sheet that it cannot do without. */
export function findFiles(text: string, kind: 'html' | 'css') {
  const found = text.matchAll(kind === 'html' ? /(?:src|href)="([^"]+)"/g : /url\(\s*['"]?([^'")]+)['"]?\s*\)/g)
  return [...new Set([...found].map(([, address]) => address).filter((address) => !/^(data:|https?:|\/\/|#)/.test(address)))]
}

async function load(address: string, isPage: boolean) {
  const response = await fetch(address, { cache: 'no-cache' })
  // For a minute after a release, a new file's address can still answer with the page.
  const gotPage = response.headers.get('content-type')?.includes('text/html') ?? false
  if (!response.ok || gotPage !== isPage) throw new Error(`Could not load ${address}`)
  return response
}

const pathOf = (address: string, base = location.origin) => new URL(address, new URL(base, location.origin)).pathname

/** What the stored page needs, as far as its style sheets are there to tell. Undefined when no page is stored. */
async function neededFiles(cache: Cache) {
  const page = await cache.match(shellKey)
  if (!page) return undefined
  const paths = new Set(findFiles(await page.text(), 'html').map((file) => pathOf(file)))
  for (const path of [...paths].filter((path) => path.endsWith('.css'))) {
    const sheet = await cache.match(path)
    if (sheet) for (const file of findFiles(await sheet.text(), 'css')) paths.add(pathOf(file, path))
  }
  return paths
}

async function isShellComplete() {
  const cache = await caches.open(shellCache)
  const paths = await neededFiles(cache)
  return !!paths && (await Promise.all([...paths].map((path) => cache.match(path)))).every(Boolean)
}

/** One at a time, also between tabs, because each deletes what it has no use for. */
async function withShell(work: () => Promise<unknown>) {
  if (navigator.locks) await navigator.locks.request(shellCache, work)
  else await work()
}

/** Stores the newest page. Until all of it is there, the old one stays in use. */
async function storeShell() {
  const page = await load('/', true)
  const files = new Map<string, Response>()
  const add = async (path: string) => {
    const response = await load(path, false)
    files.set(path, response)
    if (path.endsWith('.css')) await Promise.all(findFiles(await response.clone().text(), 'css').map((file) => add(pathOf(file, path))))
  }
  await Promise.all(findFiles(await page.clone().text(), 'html').map((file) => add(pathOf(file))))

  const cache = await caches.open(shellCache)
  // A page that is open now may still ask for its fonts, so its files go only the next time.
  const before = (await neededFiles(cache)) ?? new Set()
  await Promise.all([...files].map(([path, response]) => cache.put(path, response)))
  await cache.put(shellKey, page)
  const unused = (await cache.keys()).filter(({ url }) => {
    const { pathname } = new URL(url)
    return pathname !== shellKey && !files.has(pathname) && !before.has(pathname)
  })
  await Promise.all(unused.map((request) => cache.delete(request)))
}

/** Brings a stored page up to date for the next opening. Without one, pages come from the network anyway. */
export async function renewShell() {
  if (!canSave()) return
  await withShell(async () => {
    if (await (await caches.open(shellCache)).match(shellKey)) await storeShell()
  })
}

/** Resolves only when the show opens without a network. */
export async function saveShow(organizationId: string, productionId: string, saved: SavedShow) {
  await navigator.serviceWorker.register('/show-sw.js', { scope: shellKey })
  await withShell(storeShell)
  await navigator.serviceWorker.ready
  const cache = await caches.open(dataCache)
  await cache.put(dataKey(organizationId, productionId), Response.json(saved, { headers: { [ownerHeader]: saved.userId } }))
  // Asks the browser not to clear it when space runs low. Not waited for, because some ask the person first.
  void navigator.storage?.persist?.().catch(() => false)
}

/** The saved show, and whether the page to open it with is there too. */
export async function readShow(organizationId: string, productionId: string) {
  if (!canSave()) return null
  const response = await (await caches.open(dataCache)).match(dataKey(organizationId, productionId))
  if (!response) return null
  const registration = await navigator.serviceWorker.getRegistration(shellKey)
  const hasPage = !!registration?.active && (await isShellComplete())
  return { saved: (await response.json()) as SavedShow, hasPage }
}

export async function deleteShow(organizationId: string, productionId: string) {
  if (canSave()) await (await caches.open(dataCache)).delete(dataKey(organizationId, productionId))
}

/** Someone's sign-in can end without signing out. Whoever signs in next must not find their scripts. */
export async function deleteShowsOfOthers(userId: string) {
  if (!canSave() || !(await caches.has(dataCache))) return
  const cache = await caches.open(dataCache)
  for (const request of await cache.keys())
    if ((await cache.match(request))?.headers.get(ownerHeader) !== userId) await cache.delete(request)
}

export async function deleteAllShows() {
  if (!canSave()) return
  await caches.delete(dataCache)
  // Nothing is left to open with it, and it would only grow old.
  await withShell(() => caches.delete(shellCache))
}
