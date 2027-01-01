import { api } from './client'
import { inShowOrder, type Cue } from './cues'
import { deleteShowsOfOthers } from './offline'
import type { ScriptLine, ScriptVersion } from './scripts'

/** All that is needed to run a show. */
export interface Show {
  title: string
  version: ScriptVersion
  lines: ScriptLine[]
  cues: Cue[]
}

/** What the server says now. "gone" also when the person may not see it any more. */
export type Latest = { state: 'signedOut' | 'gone' | 'unpublished' } | { state: 'ready'; userId: string; show: Show }

export async function fetchShow(organizationId: string, productionId: string): Promise<Latest> {
  const params = { path: { organizationId, productionId } }
  const session = await api.GET('/api/auth/session')
  if (!session.data) throw new Error('The server did not respond.')
  if (!session.data.user) return { state: 'signedOut' }
  await deleteShowsOfOthers(session.data.user.id).catch(() => undefined)

  // A version can be published between the two requests. Then the cues are for other lines, and both are asked for again.
  for (let attempt = 0; attempt < 3; attempt++) {
    const [production, script, cues] = await Promise.all([
      api.GET('/api/orgs/{organizationId}/productions/{productionId}', { params }),
      api.GET('/api/orgs/{organizationId}/productions/{productionId}/script', { params }),
      api.GET('/api/orgs/{organizationId}/productions/{productionId}/cues', { params }),
    ])
    const answers = [production, script, cues]
    if (answers.some(({ response }) => response.status === 403 || response.status === 404)) return { state: 'gone' }
    if (answers.some(({ response }) => response.status === 401)) return { state: 'signedOut' }
    if (!production.data || !script.data || !cues.data) throw new Error('The show did not load.')
    const { version, lines } = script.data
    if (!version || lines.length === 0) return { state: 'unpublished' }
    const known = new Set(lines.map(({ id }) => id))
    if (cues.data.some(({ lineId }) => !known.has(lineId))) continue
    return {
      state: 'ready',
      userId: session.data.user.id,
      show: { title: production.data.production.title, version, lines, cues: cues.data },
    }
  }
  throw new Error('The script is being changed. Please try again.')
}

/** Cues by the line they are on, in the order they are called. Those that need a place are on none. */
export function cuesByLine({ cues, lines }: Pick<Show, 'cues' | 'lines'>) {
  const byLine = new Map<string, Cue[]>()
  for (const cue of inShowOrder(cues, lines)) {
    if (cue.lostLine) continue
    const same = byLine.get(cue.lineId)
    if (same) same.push(cue)
    else byLine.set(cue.lineId, [cue])
  }
  return byLine
}

/** The place of the next line with cues, or -1. */
export const nextCueLine = (lines: Pick<ScriptLine, 'id'>[], byLine: Map<string, Cue[]>, after: number) =>
  lines.findIndex(({ id }, index) => index > after && byLine.has(id))

/** Where a line is in other lines: itself, or the one with the same text and the most alike neighbours, or else about as far in. */
export function followPlace(from: Pick<ScriptLine, 'id' | 'text'>[], index: number, to: Pick<ScriptLine, 'id' | 'text'>[]) {
  const same = to.findIndex(({ id }) => id === from[index]?.id)
  if (same >= 0) return same
  const alike = (place: number, other: number) =>
    [-3, -2, -1, 1, 2, 3].filter((step) => from[place + step] && from[place + step].text === to[other + step]?.text).length
  // When the line itself was changed, the one before it is the next best, because nothing after it was called yet.
  for (let place = index; place >= Math.max(0, index - 20); place--) {
    let best = { other: -1, score: -1, distance: 0 }
    to.forEach(({ text }, other) => {
      if (text !== from[place]?.text) return
      const [score, distance] = [alike(place, other), Math.abs(other - place)]
      if (score > best.score || (score === best.score && distance < best.distance)) best = { other, score, distance }
    })
    // A lone "Yes." far away says nothing.
    if (best.score > 0) return best.other
  }
  return Math.max(0, Math.min(index, to.length - 1))
}

// Storage can be full or forbidden. The show goes on without it.
export function readSetting(key: string) {
  try {
    return localStorage.getItem(key)
  } catch {
    return null
  }
}

export function writeSetting(key: string, value: string) {
  try {
    localStorage.setItem(key, value)
  } catch {
    // As above.
  }
}

const hoursKept = 6
const placeKey = (productionId: string) => `show-place-${productionId}`

/** So that a reload in the middle of a show goes on where it was. The next evening starts at the top again. */
export const rememberPlace = (productionId: string, lineId: string, index: number, now = Date.now()) =>
  writeSetting(placeKey(productionId), JSON.stringify({ lineId, index, at: now }))

export function recallPlace(productionId: string, lines: Pick<ScriptLine, 'id'>[], now = Date.now()) {
  const { lineId, index, at } = JSON.parse(readSetting(placeKey(productionId)) ?? '{}')
  if (!(now - at < hoursKept * 3_600_000)) return 0
  const place = lines.findIndex(({ id }) => id === lineId)
  return place >= 0 ? place : Math.min(index, lines.length - 1)
}
