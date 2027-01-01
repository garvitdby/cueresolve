import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import type { Role } from './organizations'
import { productionsKey } from './productions'
import { addDays } from './schedule'
import type { components } from './schema'

export type EventReport = components['schemas']['EventReportResponse']
export type Attendance = components['schemas']['Attendance']
export type ReportDetails = components['schemas']['ReportDetails']
export type ReportNote = components['schemas']['ReportNoteResponse']

export const attendanceNames: Record<Attendance, string> = {
  Present: 'Present',
  Late: 'Late',
  Absent: 'Absent',
  Excused: 'Excused',
}
export const attendances = Object.keys(attendanceNames) as Attendance[]

/** The server enforces this; the app only uses it to hide what would be refused. */
export const canManageReports = (role: Role) => role === 'Admin' || role === 'ProductionManager' || role === 'StageManager'

export const reportKey = (organizationId: string, eventId: string) => ['organizations', organizationId, 'report', eventId]

/** Null when the event does not exist. */
export function useReport(organizationId: string, eventId: string, enabled: boolean) {
  return useQuery({
    queryKey: reportKey(organizationId, eventId),
    enabled,
    queryFn: async () => {
      const { data, response } = await api.GET('/api/orgs/{organizationId}/events/{eventId}/report', {
        params: { path: { organizationId, eventId } },
      })
      if (response.status === 404 || response.status === 400) return null
      if (!data) throw new Error('Could not load the report')
      return data
    },
  })
}

export function useReports(organizationId: string, productionId: string) {
  return useQuery({
    queryKey: [...productionsKey(organizationId), productionId, 'reports'],
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/productions/{productionId}/reports', {
        params: { path: { organizationId, productionId } },
      })
      if (!data) throw new Error('Could not load the reports')
      return data
    },
  })
}

/** Such as "12 present, 1 late, 2 not recorded". Kinds that nobody has are left out. */
export function describeAttendance(counts: { called: number; present: number; late: number; absent: number; excused: number }) {
  const { called, present, late, absent, excused } = counts
  const open = called - present - late - absent - excused
  const parts = [
    present > 0 && `${present} present`,
    late > 0 && `${late} late`,
    absent > 0 && `${absent} absent`,
    excused > 0 && `${excused} excused`,
    open > 0 && `${open} not recorded`,
  ]
  return parts.filter(Boolean).join(', ') || 'Nobody called'
}

export function countAttendance(people: Pick<EventReport['people'][number], 'attendance'>[]) {
  const count = (kind: Attendance) => people.filter(({ attendance }) => attendance === kind).length
  return describeAttendance({
    called: people.length,
    present: count('Present'),
    late: count('Late'),
    absent: count('Absent'),
    excused: count('Excused'),
  })
}

const minutes = (wall: string) => Date.parse(`${wall}Z`) / 60_000

/** How late someone is who arrives now, when that is a sensible number. Both are clock times in the organization. */
export function minutesLate(calledAt: string, now: string) {
  const late = Math.floor(minutes(now) - minutes(calledAt))
  return late >= 1 && late <= 240 ? late : null
}

/** The time on the day that brings it closest to when it was planned, so 00:20 after a show until 23:30 is the next day. */
export function closestTo(planned: string, time: string) {
  const day = planned.slice(0, 10)
  return [-1, 0, 1]
    .map((days) => `${addDays(day, days)}T${time}:00`)
    .reduce((best, wall) => (Math.abs(minutes(wall) - minutes(planned)) < Math.abs(minutes(best) - minutes(planned)) ? wall : best))
}

/** A task holds a short title, so a longer note goes into the task's own note. */
export const taskFromNote = (text: string) => {
  const line = text.replace(/\s+/g, ' ')
  return line.length <= 200 ? { title: line, note: '' } : { title: `${line.slice(0, 199)}…`, note: text }
}
