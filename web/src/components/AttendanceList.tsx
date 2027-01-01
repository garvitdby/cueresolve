import { onlineManager, useMutation, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { useOutletContext } from 'react-router'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { attendanceNames, attendances, countAttendance, minutesLate, reportKey, type Attendance, type EventReport } from '../api/reports'
import { formatTimeOn, wallNow } from '../api/schedule'
import type { CurrentOrganization } from '../pages/Organization'
import { Button } from './Button'

const pressed: Record<Attendance, string> = {
  Present: 'border-tape-green bg-tape-green text-white',
  Late: 'border-tape-yellow bg-tape-yellow text-ink',
  Absent: 'border-danger bg-danger text-white',
  Excused: 'border-ink-soft bg-ink-soft text-white',
}

/** Who came. Every tap is saved at once, because a phone may go back into a pocket at any moment. */
export function AttendanceList({ report }: { report: EventReport }) {
  const { id, timeZone } = useOutletContext<CurrentOrganization>()
  const queryClient = useQueryClient()
  const rest = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.POST('/api/orgs/{organizationId}/events/{eventId}/attendance/rest-present', {
        params: { path: { organizationId: id, eventId: report.eventId } },
      })
      if (!response.ok) throw failure(error, 'Attendance was not saved. Please try again.')
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: reportKey(id, report.eventId) }),
  })
  // Nobody can be there before their own call.
  const now = wallNow(timeZone)
  const called = report.people.filter(({ startsAt }) => startsAt <= now)
  const open = called.filter(({ attendance }) => !attendance).length

  return (
    <section aria-labelledby="attendance">
      <h3 id="attendance" className="text-xl font-bold">
        Attendance
      </h3>
      <p role="status" className="mt-2">
        {countAttendance(report.people)}
      </p>
      {report.people.length > 0 && (
        <ul className="mt-3 divide-y divide-line border-y border-line">
          {report.people.map((person) => (
            <Person key={person.contactId} report={report} person={person} />
          ))}
        </ul>
      )}
      {report.isOpen && open > 0 && (
        <Button look="secondary" onClick={() => rest.mutate()} disabled={rest.isPending} className="mt-4">
          {called.length < report.people.length
            ? 'Everyone else called so far is present'
            : open === called.length
              ? 'Everyone is present'
              : 'Everyone else is present'}
        </Button>
      )}
      <Waiting isPaused={rest.isPaused} />
      {rest.isError && (
        <p role="alert" className="mt-2 font-semibold text-danger">
          {rest.error.message}
        </p>
      )}
    </section>
  )
}

function Person({ report, person }: { report: EventReport; person: EventReport['people'][number] }) {
  const { id, timeZone } = useOutletContext<CurrentOrganization>()
  const queryClient = useQueryClient()
  const save = useMutation({
    // One after the other, so the last tap wins.
    scope: { id: `attendance ${report.eventId} ${person.contactId}` },
    mutationFn: async (body: { attendance: Attendance | null; minutesLate: number | null }) => {
      const { response, error } = await api.PUT('/api/orgs/{organizationId}/events/{eventId}/calls/{contactId}/attendance', {
        params: { path: { organizationId: id, eventId: report.eventId, contactId: person.contactId } },
        body,
      })
      if (!response.ok) throw failure(error, 'Not saved. Please try again.')
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: reportKey(id, report.eventId) }),
  })
  const shown = save.isPending ? save.variables : person

  return (
    <li className="py-3">
      <div role="group" aria-label={person.name} className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
        <p className="min-w-0 break-words">
          <span className="font-semibold">{person.name}</span>{' '}
          <span className="text-ink-soft">
            {formatTimeOn(person.startsAt, report.startsAt)}
            {person.reply === 'Declined' && ', said not coming'}
          </span>
        </p>
        <div className="flex flex-wrap gap-2">
          {attendances.map((kind) => {
            const isPressed = shown.attendance === kind
            return (
              <button
                key={kind}
                type="button"
                aria-pressed={isPressed}
                // Clearing works even when the rest is closed.
                disabled={!report.isOpen && !isPressed}
                onClick={() =>
                  save.mutate(
                    isPressed
                      ? { attendance: null, minutesLate: null }
                      : { attendance: kind, minutesLate: kind === 'Late' ? minutesLate(person.startsAt, report.endsAt, wallNow(timeZone)) : null },
                  )
                }
                className={`min-h-11 rounded border px-3 font-semibold ${isPressed ? pressed[kind] : 'border-ink-soft bg-sheet disabled:opacity-60'}`}
              >
                {attendanceNames[kind]}
              </button>
            )
          })}
        </div>
      </div>
      {shown.attendance === 'Late' && (
        <MinutesLate
          key={shown.minutesLate}
          name={person.name}
          minutes={shown.minutesLate}
          disabled={!report.isOpen}
          onSave={(minutes) => save.mutate({ attendance: 'Late', minutesLate: minutes })}
        />
      )}
      <Waiting isPaused={save.isPaused} />
      {save.isError && (
        <p role="alert" className="mt-2 font-semibold text-danger">
          {save.error.message}
        </p>
      )}
    </li>
  )
}

/** Without a connection, a choice looks made but has reached nobody. */
function Waiting({ isPaused }: { isPaused: boolean }) {
  const isWaiting = isPaused && !onlineManager.isOnline()
  useEffect(() => {
    if (!isWaiting) return
    const warn = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [isWaiting])
  return isWaiting && <p className="mt-2 font-semibold text-danger">No connection. Not saved yet, so keep this page open.</p>
}

function MinutesLate(props: { name: string; minutes: number | null; disabled: boolean; onSave: (minutes: number | null) => void }) {
  const [text, setText] = useState(props.minutes?.toString() ?? '')
  return (
    <form
      className="mt-2 flex items-center gap-2 sm:justify-end"
      onSubmit={(event) => {
        event.preventDefault()
        // Leaving the field saves it.
        ;(document.activeElement as HTMLElement | null)?.blur()
      }}
    >
      <input
        type="number"
        inputMode="numeric"
        min={1}
        max={600}
        aria-label={`Minutes ${props.name} was late`}
        value={text}
        disabled={props.disabled}
        onChange={(event) => setText(event.target.value)}
        onBlur={(event) => {
          const minutes = text === '' ? null : Number(text)
          if (minutes !== props.minutes && event.target.reportValidity()) props.onSave(minutes)
        }}
        className="field w-24"
      />
      <span>minutes late</span>
    </form>
  )
}
