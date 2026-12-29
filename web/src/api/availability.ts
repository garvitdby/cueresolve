import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import { formatDate } from './productions'
import type { components } from './schema'
import { formatDay, formatTimes } from './schedule'

export type Unavailability = components['schemas']['UnavailabilityResponse']
export type UnavailabilityRequest = components['schemas']['UnavailabilityRequest']
export type AffectedEvent = components['schemas']['AffectedEventResponse']
export type Weekday = components['schemas']['DayOfWeek']

export const weekdays: Weekday[] = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']

/** Your own dates without a contact, or someone else's, which only people who manage the schedule may see. */
export function useUnavailability(organizationId: string, contactId?: string) {
  return useQuery({
    queryKey: ['organizations', organizationId, 'unavailability', contactId ?? 'own'],
    queryFn: async () => {
      const { data } = contactId
        ? await api.GET('/api/orgs/{organizationId}/contacts/{contactId}/unavailability', {
            params: { path: { organizationId, contactId } },
          })
        : await api.GET('/api/orgs/{organizationId}/unavailability', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load the unavailable dates')
      return data
    },
  })
}

/** Such as "Every Monday and Tuesday, 10:00 am to 4:00 pm, from 1 Jan 2027". */
export function describeDates({ firstDay, lastDay, startTime, endTime, weekdays }: Omit<Unavailability, 'id' | 'reason'>) {
  const times = startTime && endTime
    ? `, ${formatTimes({ startsAt: `${firstDay}T${startTime}`, endsAt: `${firstDay}T${endTime}` })}`
    : ''
  if (weekdays.length > 0) {
    const days = weekdays.length === 1 ? weekdays[0] : `${weekdays.slice(0, -1).join(', ')} and ${weekdays.at(-1)}`
    return `Every ${days}${times}, from ${formatDate(firstDay)}${lastDay ? ` to ${formatDate(lastDay)}` : ''}`
  }
  // Safari only reads a date with a time zone when it also has a time.
  const day = (date: string) => formatDay(`${date}T00:00:00`)
  if (!lastDay || lastDay === firstDay) return `${day(firstDay)}${times}`
  return `${day(firstDay)} to ${day(lastDay)}`
}

export const isOver = ({ lastDay }: Pick<Unavailability, 'lastDay'>, today: string) => lastDay !== null && lastDay < today
