import { useQuery, type QueryClient } from '@tanstack/react-query'
import { api } from './client'
import { cuesKey } from './cues'
import type { Role } from './organizations'
import { productionsKey } from './productions'
import type { components } from './schema'

export type ScriptLine = components['schemas']['ScriptLineResponse']
export type ScriptLineKind = components['schemas']['ScriptLineKind']
export type ScriptVersion = components['schemas']['ScriptVersionResponse']
export type ScriptEdit = components['schemas']['ScriptEditResponse']
type VersionDetail = components['schemas']['ScriptVersionDetailResponse']

export const lineKindNames: Record<ScriptLineKind, string> = {
  Speech: 'Speech',
  Direction: 'Stage direction',
  Scene: 'Scene heading',
  Act: 'Act heading',
}
export const lineKinds = Object.keys(lineKindNames) as ScriptLineKind[]

/** The server enforces this; the app only uses it to hide what would be refused. */
export const canManageScripts = (role: Role) => role === 'Admin' || role === 'ProductionManager' || role === 'StageManager'

// Whole scripts are large and change rarely, so they are not loaded again each time the window gets the focus.
const staleTime = 5 * 60_000

export const scriptKey = (organizationId: string, productionId: string) => [...productionsKey(organizationId), productionId, 'script']
export const versionKey = (organizationId: string, productionId: string, versionId: string) => [
  ...scriptKey(organizationId, productionId),
  versionId,
]

/** Null when the production does not exist. */
export function useScript(organizationId: string, productionId: string) {
  return useQuery({
    queryKey: scriptKey(organizationId, productionId),
    staleTime,
    queryFn: async () => {
      const { data, response } = await api.GET('/api/orgs/{organizationId}/productions/{productionId}/script', {
        params: { path: { organizationId, productionId } },
      })
      if (response.status === 404) return null
      if (!data) throw new Error('Could not load the script')
      return data
    },
  })
}

/** A version to correct. Null when it was replaced or deleted. */
export function useScriptVersion(organizationId: string, productionId: string, versionId: string) {
  return useQuery({
    queryKey: versionKey(organizationId, productionId, versionId),
    staleTime,
    queryFn: async () => {
      const { data, response } = await api.GET('/api/orgs/{organizationId}/productions/{productionId}/script/versions/{versionId}', {
        params: { path: { organizationId, productionId, versionId } },
      })
      if (response.status === 404) return null
      if (!data) throw new Error('Could not load the script')
      return data
    },
  })
}

/** Puts what an edit changed into the lines that are already loaded. */
export function applyEdit(lines: ScriptLine[], edit: ScriptEdit): ScriptLine[] {
  const changed = new Set([...edit.lines.map(({ id }) => id), edit.removedId])
  return [...lines.filter(({ id }) => !changed.has(id)), ...edit.lines].sort((a, b) => a.position - b.position)
}

export async function saveEdit(
  queryClient: QueryClient,
  organizationId: string,
  productionId: string,
  versionId: string,
  edit: ScriptEdit,
) {
  const queryKey = versionKey(organizationId, productionId, versionId)
  // An earlier renumbering may still have to be loaded, and the next line would stop that.
  const isOutdated = edit.isRenumbered || queryClient.getQueryState(queryKey)?.isInvalidated
  await queryClient.cancelQueries({ queryKey })
  queryClient.setQueryData<VersionDetail | null>(queryKey, (detail) => detail && { ...detail, lines: applyEdit(detail.lines, edit) })
  // Waited for, because new and old positions cannot be sorted together.
  if (isOutdated) await queryClient.invalidateQueries({ queryKey })
  // Splitting a line can move its cues.
  void queryClient.invalidateQueries({ queryKey: cuesKey(organizationId, productionId) })
  // The page to read it on is loaded again when it is next opened.
  void queryClient.invalidateQueries({ queryKey: scriptKey(organizationId, productionId), exact: true })
}

export interface ScriptSection {
  id: string
  title: string
  isAct: boolean
  lines: ScriptLine[]
}

/** One section for every act and scene heading, which is its first line. Text before the first heading gets its own. */
export function splitSections(lines: ScriptLine[]): ScriptSection[] {
  const sections: ScriptSection[] = []
  for (const line of lines) {
    const isHeading = line.kind === 'Act' || line.kind === 'Scene'
    if (isHeading || sections.length === 0) {
      sections.push({ id: line.id, title: isHeading ? line.text : 'Before the first scene', isAct: line.kind === 'Act', lines: [line] })
    } else sections.at(-1)!.lines.push(line)
  }
  return sections
}

/** Who speaks, those with the most lines first. */
export function speakersOf(lines: Pick<ScriptLine, 'speaker'>[]) {
  const counts = new Map<string, number>()
  for (const { speaker } of lines) if (speaker) counts.set(speaker, (counts.get(speaker) ?? 0) + 1)
  return [...counts].map(([name, count]) => ({ name, lines: count })).sort((a, b) => b.lines - a.lines)
}

/** Sections in which someone speaks, with only the heading and their own lines. */
export function onlySpeaker(sections: ScriptSection[], speaker: string): ScriptSection[] {
  return sections
    .filter(({ lines }) => lines.some((line) => line.speaker === speaker))
    .map((section) => ({
      ...section,
      lines: section.lines.filter((line) => line.kind === 'Act' || line.kind === 'Scene' || line.speaker === speaker),
    }))
}
