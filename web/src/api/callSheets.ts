import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import { departmentNames } from './productions'
import { eventTypeNames, formatDay, formatTimes, type ScheduledEvent } from './schedule'
import type { components } from './schema'

export type CallSheet = components['schemas']['CallSheetResponse']
export type EventCallSheet = components['schemas']['EventCallSheetResponse']
export type CallReply = components['schemas']['CallReply']

export const replyNames: Record<CallReply, string> = { Confirmed: 'Coming', Declined: 'Not coming' }

export const callSheetKey = (organizationId: string, eventId: string) => ['organizations', organizationId, 'call-sheet', eventId]

/** Null when the event does not exist. */
export function useCallSheet(organizationId: string, eventId: string) {
  return useQuery({
    queryKey: callSheetKey(organizationId, eventId),
    queryFn: async () => {
      const { data, response } = await api.GET('/api/orgs/{organizationId}/events/{eventId}/call-sheet', {
        params: { path: { organizationId, eventId } },
      })
      if (response.status === 404 || response.status === 400) return null
      if (!data) throw new Error('Could not load the call sheet')
      return data
    },
  })
}

/** Who they play, or else where they work. */
export const jobOf = ({ characters, departments }: CallSheet['people'][number]) =>
  (characters.length > 0
    ? characters.map(({ name, part }) => (part === 'Understudy' ? `${name} (understudy)` : name))
    : departments.map((department) => departmentNames[department])
  ).join(', ')

export const sheetName = ({ productionTitle, type, title }: Pick<CallSheet, 'productionTitle' | 'type' | 'title'>) =>
  [productionTitle, eventTypeNames[type], title].filter(Boolean).join(', ')

/** The token goes after the #, which browsers never send to a server. */
export const sheetLink = (token: string) => `${window.location.origin}/call-sheet#${token}`

export const shareText = (sheet: CallSheet, link: string) =>
  `${sheet.isCancelled ? 'CANCELLED. ' : ''}Call sheet: ${sheetName(sheet)}\n${formatDay(sheet.startsAt)}, ${formatTimes(sheet)}${sheet.venueName ? `\n${sheet.venueName}` : ''}\n${link}`

/** Such as "3 coming, 1 not coming (Ravi), 2 not answered". */
export function countReplies(called: ScheduledEvent['called']) {
  const declined = called.filter(({ reply }) => reply === 'Declined').map(({ name }) => name)
  const open = called.filter(({ reply }) => reply === null).length
  return [
    `${called.length - declined.length - open} coming`,
    declined.length > 0 && `${declined.length} not coming (${declined.join(', ')})`,
    open > 0 && `${open} not answered`,
  ]
    .filter(Boolean)
    .join(', ')
}
