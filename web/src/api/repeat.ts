import { useQuery } from '@tanstack/react-query'
import { weekdays, type Weekday } from './availability'
import { api } from './client'
import { failure } from './organizations'
import { addDays } from './schedule'
import type { components } from './schema'

export type RepeatedEvents = components['schemas']['RepeatedEventsRequest']

// The server refuses more.
export const maxRepeatEvents = 60
export const maxRepeatWeeks = 26

/** Undefined while a date is still being typed. */
export const weekdayOf = (day: string): Weekday | undefined =>
  isDay(day) ? weekdays[(new Date(`${day}T00:00:00Z`).getUTCDay() + 6) % 7] : undefined

const isDay = (day: string) => /^\d{4}-\d\d-\d\d$/.test(day)

export const lastRepeatDay = (first: string) => (isDay(first) ? addDays(first, maxRepeatWeeks * 7) : undefined)

/** Every chosen weekday from the first day to the last, both included. */
export function repeatDays(first: string, last: string, chosen: Weekday[]) {
  if (!isDay(first) || !isDay(last)) return []
  return Array.from({ length: maxRepeatWeeks * 7 + 1 }, (_, index) => addDays(first, index)).filter(
    (day) => day <= last && chosen.includes(weekdayOf(day)!),
  )
}

/** What stands in the way on each date. Always asked again, because others may be scheduling too. */
export function useEventCheck(
  organizationId: string,
  { productionId, venueId, contactIds, times }: components['schemas']['EventCheckRequest'],
) {
  const body = { productionId, venueId, contactIds, times }
  return useQuery({
    queryKey: ['event-check', organizationId, body],
    gcTime: 0,
    retry: false,
    // The list must not change while someone is choosing from it.
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    queryFn: async () => {
      const { data, error } = await api.POST('/api/orgs/{organizationId}/events/check', {
        params: { path: { organizationId } },
        body,
      })
      if (!data) throw failure(error, 'The dates were not checked. Please try again.')
      return data
    },
  })
}
