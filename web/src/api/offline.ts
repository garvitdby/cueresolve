import type { Show } from './show'

/** The page itself: its code, styles and fonts. Nothing personal. The service worker reads it. */
const shellCache = 'show-shell'
/** Scripts and cues. Deleted when signing out. */
const dataCache = 'show-data'
const shellKey = '/show/'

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

/** Stores the newest page. Until all of it is there, the old one stays in use. */
export async function saveShell() {
  const page = await load('/', true)
  const files = new Map<string, Response>()
  const add = async (address: string) => {
    const path = new URL(address, location.origin).pathname
    const response = await load(path, false)
    files.set(path, response)
    if (!path.endsWith('.css')) return
    const inside = findFiles(await response.clone().text(), 'css')
    await Promise.all(inside.map((file) => add(new URL(file, new URL(path, location.origin)).pathname)))
  }
  await Promise.all(findFiles(await page.clone().text(), 'html').map(add))

  const cache = await caches.open(shellCache)
  await Promise.all([...files].map(([path, response]) => cache.put(path, response)))
  await cache.put(shellKey, page)
  const unused = (await cache.keys()).filter(({ url }) => {
    const { pathname } = new URL(url)
    return pathname !== shellKey && !files.has(pathname)
  })
  await Promise.all(unused.map((request) => cache.delete(request)))
}

/** Resolves only when the show opens without a network. */
export async function saveShow(organizationId: string, productionId: string, saved: SavedShow) {
  await navigator.serviceWorker.register('/show-sw.js', { scope: shellKey })
  await saveShell()
  await navigator.serviceWorker.ready
  const cache = await caches.open(dataCache)
  await cache.put(dataKey(organizationId, productionId), Response.json(saved))
  // Asks the browser not to clear it when space runs low. It may say no.
  await navigator.storage?.persist?.().catch(() => false)
}

/** The saved show, and whether the page to open it with is there too. */
export async function readShow(organizationId: string, productionId: string) {
  if (!canSave()) return null
  const response = await (await caches.open(dataCache)).match(dataKey(organizationId, productionId))
  if (!response) return null
  const registration = await navigator.serviceWorker.getRegistration(shellKey)
  const hasPage = !!registration?.active && !!(await (await caches.open(shellCache)).match(shellKey))
  return { saved: (await response.json()) as SavedShow, hasPage }
}

export async function deleteShow(organizationId: string, productionId: string) {
  if (canSave()) await (await caches.open(dataCache)).delete(dataKey(organizationId, productionId))
}

export async function deleteAllShows() {
  if (canSave()) await caches.delete(dataCache)
}
