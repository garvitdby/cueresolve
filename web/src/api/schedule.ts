import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { api } from './client'
import { failure, type Role } from './organizations'
import { formatDate } from './productions'
import type { components } from './schema'

export type ScheduledEvent = components['schemas']['EventResponse']
export type EventType = components['schemas']['EventType']
export type Conflict = components['schemas']['ConflictResponse']
export type Venue = components['schemas']['VenueResponse']

export const eventTypeNames: Record<EventType, string> = {
  Rehearsal: 'Rehearsal',
  Performance: 'Performance',
  WorkCall: 'Work call',
}
export const eventTypes = Object.keys(eventTypeNames) as EventType[]

/** The server enforces this; the app only uses it to hide what would be refused. */
export const canManageSchedule = (role: Role) =>
  role === 'Admin' || role === 'ProductionManager' || role === 'StageManager'

/** Days are written as 2027-01-12. The last one is left out. */
export function useEvents(organizationId: string, from: string, to: string) {
  return useQuery({
    queryKey: ['organizations', organizationId, 'events', from, to],
    placeholderData: keepPreviousData,
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/events', {
        params: { path: { organizationId }, query: { from, to } },
      })
      if (!data) throw new Error('Could not load the events')
      return data
    },
  })
}

export function useMySchedule(organizationId: string) {
  return useQuery({
    queryKey: ['organizations', organizationId, 'my-schedule'],
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/my-schedule', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load your schedule')
      return data
    },
  })
}

export function useVenues(organizationId: string) {
  return useQuery({
    queryKey: ['organizations', organizationId, 'venues'],
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/venues', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load the venues')
      return data
    },
  })
}

/** Refused because people cannot come. Unlike other refusals, a reason gets past it. */
export class ConflictError extends Error {
  readonly conflicts: Conflict[]
  constructor(message: string, conflicts: Conflict[]) {
    super(message)
    this.conflicts = conflicts
  }
}

export function eventFailure(error: unknown, fallback: string): Error {
  const failed = failure(error, fallback)
  const conflicts = (error as { conflicts?: Conflict[] | null } | undefined)?.conflicts
  return conflicts?.length ? new ConflictError(failed.message, conflicts) : failed
}

/** Such as "Ravi is called to a rehearsal for Hamlet, 6:00 pm to 9:00 pm". */
export function describeConflict({ name, kind, startsAt, endsAt, productionTitle, eventType }: Conflict) {
  const times = startsAt && endsAt ? formatTimes({ startsAt, endsAt }) : ''
  if (kind === 'Unavailable') return `${name} is unavailable${times && `, ${times}`}`
  return `${name} is called to a ${eventType ? eventTypeNames[eventType].toLowerCase() : 'event'} for ${productionTitle}, ${times}`
}

export const isCalled = (event: ScheduledEvent) => event.called.some(({ isYou }) => isYou)

// Event times are what a clock shows in the organization's time zone, written without an offset.
// Treating them as UTC everywhere keeps the device's own time zone out of it.
const asUtc = (wall: string) => new Date(`${wall}Z`)
const weekdayFormat = new Intl.DateTimeFormat('en-IN', { weekday: 'short', timeZone: 'UTC' })
const timeFormat = new Intl.DateTimeFormat('en-IN', { hour: 'numeric', minute: '2-digit', timeZone: 'UTC' })

const monthFormat = new Intl.DateTimeFormat('en-IN', { month: 'long', year: 'numeric', timeZone: 'UTC' })

/** Keeps the order the events came in. */
export function groupByMonth<T extends Pick<ScheduledEvent, 'startsAt'>>(events: T[]) {
  const months: { month: string; events: T[] }[] = []
  for (const event of events) {
    const month = monthFormat.format(asUtc(event.startsAt))
    const last = months.at(-1)
    if (last?.month === month) last.events.push(event)
    else months.push({ month, events: [event] })
  }
  return months
}

export const formatDay = (wall: string) => `${weekdayFormat.format(asUtc(wall))}, ${formatDate(wall.slice(0, 10))}`

export function formatTimes({ startsAt, endsAt }: Pick<ScheduledEvent, 'startsAt' | 'endsAt'>) {
  const nextDay = startsAt.slice(0, 10) === endsAt.slice(0, 10) ? '' : ' the next day'
  return `${timeFormat.format(asUtc(startsAt))} to ${timeFormat.format(asUtc(endsAt))}${nextDay}`
}

/** A time that belongs to an event starting at the other one, such as "12:30 am the next day". */
export function formatTimeOn(wall: string, startsAt: string) {
  const [day, first] = [wall.slice(0, 10), startsAt.slice(0, 10)]
  return `${timeFormat.format(asUtc(wall))}${day === first ? '' : day > first ? ' the next day' : ' the day before'}`
}

/** What a clock in this time zone shows right now, such as 2027-01-12T18:00:00. */
export function wallNow(timeZone: string, now = new Date()) {
  // Swedish dates are already written in this order.
  return now.toLocaleString('sv-SE', { timeZone }).replace(' ', 'T')
}

export function addDays(day: string, days: number) {
  const date = new Date(`${day}T00:00:00Z`)
  date.setUTCDate(date.getUTCDate() + days)
  return date.toISOString().slice(0, 10)
}

/** An end earlier than the start is on the next day. */
export const endsNextDay = (start: string, end: string) => end !== '' && end < start

export function toTimes(day: string, start: string, end: string) {
  return {
    startsAt: `${day}T${start}:00`,
    endsAt: `${endsNextDay(start, end) ? addDays(day, 1) : day}T${end}:00`,
  }
}

/** The event as it is now, for a dialog that was opened with an older copy. */
export const latest = (events: ScheduledEvent[] | undefined, opened: ScheduledEvent) =>
  events?.find(({ id }) => id === opened.id) ?? opened
