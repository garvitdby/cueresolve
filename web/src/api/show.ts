import { api } from './client'
import { inShowOrder, type Cue } from './cues'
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

const hoursKept = 6
const placeKey = (productionId: string) => `show-place-${productionId}`

/** So that a reload in the middle of a show goes on where it was. The next evening starts at the top again. */
export function rememberPlace(productionId: string, lineId: string, now = Date.now()) {
  try {
    localStorage.setItem(placeKey(productionId), JSON.stringify({ lineId, at: now }))
  } catch {
    // Storage can be full or forbidden. The show goes on without it.
  }
}

export function recallPlace(productionId: string, lines: Pick<ScriptLine, 'id'>[], now = Date.now()) {
  try {
    const { lineId, at } = JSON.parse(localStorage.getItem(placeKey(productionId)) ?? '{}')
    if (now - at < hoursKept * 3_600_000) return Math.max(0, lines.findIndex(({ id }) => id === lineId))
  } catch {
    // As above.
  }
  return 0
}
