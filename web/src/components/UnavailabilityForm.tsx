import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { weekdays, type AffectedEvent, type UnavailabilityRequest, type Weekday } from '../api/availability'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { eventTypeNames, formatDay, formatTimes } from '../api/schedule'
import { Button } from './Button'
import { Dialog } from './Dialog'

interface Props {
  organizationId: string
  /** Left out for your own dates. */
  person?: { id: string; name: string }
  today: string
  onClose: () => void
}

const shownEvents = 5

export function UnavailabilityForm({ organizationId, person, today, onClose }: Props) {
  const [isWeekly, setIsWeekly] = useState(false)
  const [days, setDays] = useState<Weekday[]>([])
  const [firstDay, setFirstDay] = useState(today)
  const [lastDay, setLastDay] = useState('')
  const [isAllDay, setIsAllDay] = useState(true)
  const [start, setStart] = useState('10:00')
  const [end, setEnd] = useState('18:00')
  const [reason, setReason] = useState('')
  const queryClient = useQueryClient()
  // Hours only make sense for one day at a time.
  const hasLastDay = isWeekly || isAllDay

  const save = useMutation({
    mutationFn: async () => {
      const body: UnavailabilityRequest = {
        firstDay,
        lastDay: (hasLastDay && lastDay) || (isWeekly ? null : firstDay),
        startTime: isAllDay ? null : `${start}:00`,
        endTime: isAllDay ? null : `${end}:00`,
        weekdays: isWeekly ? days : [],
        reason: person ? null : reason,
      }
      const { data, error } = person
        ? await api.POST('/api/orgs/{organizationId}/contacts/{contactId}/unavailability', {
            params: { path: { organizationId, contactId: person.id } },
            body,
          })
        : await api.POST('/api/orgs/{organizationId}/unavailability', { params: { path: { organizationId } }, body })
      if (!data) throw failure(error, 'The dates were not saved. Please try again.')
      return data.affectedEvents
    },
    onSuccess: async (affected) => {
      await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
      if (affected.length === 0) onClose()
    },
  })

  if (save.data?.length) return <Affected events={save.data} name={person?.name} onClose={onClose} />

  return (
    <Dialog title={person ? `Add dates for ${person.name}` : 'Add unavailable dates'} onClose={onClose}>
      <form
        className="mt-4 grid gap-4"
        onSubmit={(submitted) => {
          submitted.preventDefault()
          save.mutate()
        }}
      >
        <fieldset>
          <legend className="sr-only">How often</legend>
          <div className="flex flex-wrap gap-x-6">
            <Choice type="radio" name="often" label="Once" checked={!isWeekly} onChange={() => setIsWeekly(false)} />
            <Choice type="radio" name="often" label="Every week" checked={isWeekly} onChange={() => setIsWeekly(true)} />
          </div>
        </fieldset>
        {isWeekly && (
          <fieldset>
            <legend className="font-semibold">On</legend>
            <div className="grid grid-cols-2 gap-x-4">
              {weekdays.map((day) => (
                <Choice
                  key={day}
                  type="checkbox"
                  label={day}
                  checked={days.includes(day)}
                  onChange={(isOn) => setDays(isOn ? [...days, day] : days.filter((other) => other !== day))}
                />
              ))}
            </div>
          </fieldset>
        )}
        <Choice type="checkbox" label="All day" checked={isAllDay} onChange={setIsAllDay} />
        {!isAllDay && (
          <div className="grid grid-cols-2 gap-4">
            <Field label="From" type="time" value={start} onChange={setStart} required />
            <Field label="Until" type="time" value={end} onChange={setEnd} required />
          </div>
        )}
        <div className="grid gap-4 sm:grid-cols-2">
          <Field
            label={hasLastDay ? 'First day' : 'Date'}
            type="date"
            value={firstDay}
            onChange={setFirstDay}
            required
          />
          {hasLastDay && (
            <Field label="Last day (optional)" type="date" value={lastDay} onChange={setLastDay} min={firstDay} />
          )}
        </div>
        {hasLastDay && (
          <p className="-mt-2 text-ink-soft">
            {isWeekly ? 'Without a last day, it repeats until you remove it.' : 'Leave the last day empty for a single day.'}
          </p>
        )}
        {!person && (
          <div>
            <label className="font-semibold">
              Reason (optional)
              <input
                value={reason}
                onChange={(change) => setReason(change.target.value)}
                maxLength={200}
                autoComplete="off"
                className="field mt-1 w-full font-normal"
              />
            </label>
            <p className="text-ink-soft">Only you can read this.</p>
          </div>
        )}
        {save.isError && (
          <p role="alert" className="font-semibold break-words text-danger">
            {save.error.message}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button look="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" disabled={save.isPending || (isWeekly && days.length === 0)}>
            Save
          </Button>
        </div>
      </form>
    </Dialog>
  )
}

function Affected({ events, name, onClose }: { events: AffectedEvent[]; name?: string; onClose: () => void }) {
  return (
    <Dialog title="Dates saved" onClose={onClose}>
      <p className="mt-3 break-words">
        {name ? `${name} is` : 'You are'} already called to {events.length === 1 ? 'an event' : `${events.length} events`} then:
      </p>
      <ul className="mt-3 divide-y divide-line border-y border-line">
        {events.slice(0, shownEvents).map((event) => (
          <li key={event.id} className="py-2">
            <p className="font-semibold break-words">
              {eventTypeNames[event.type]} for {event.productionTitle}
            </p>
            <p className="text-ink-soft">
              {formatDay(event.startsAt)}, {formatTimes(event)}
            </p>
          </li>
        ))}
      </ul>
      {events.length > shownEvents && <p className="mt-2">And {events.length - shownEvents} more.</p>}
      <p className="mt-3">
        {name
          ? 'These events now show a conflict in the calendar.'
          : 'Whoever plans the schedule sees a conflict on these events. Tell them too, so they notice in time.'}
      </p>
      <div className="mt-6 flex justify-end">
        <Button onClick={onClose}>Close</Button>
      </div>
    </Dialog>
  )
}

interface ChoiceProps {
  type: 'checkbox' | 'radio'
  name?: string
  label: string
  checked: boolean
  onChange: (checked: boolean) => void
}

function Choice({ label, onChange, ...input }: ChoiceProps) {
  return (
    <label className="flex min-h-11 items-center gap-3">
      <input {...input} onChange={(change) => onChange(change.target.checked)} className="size-5 shrink-0 accent-cue" />
      {label}
    </label>
  )
}

interface FieldProps {
  label: string
  type: 'date' | 'time'
  value: string
  onChange: (value: string) => void
  required?: boolean
  min?: string
}

function Field({ label, type, onChange, min, ...input }: FieldProps) {
  const limits = type === 'date' ? { min: min || '2000-01-01', max: '2099-12-31' } : {}
  return (
    <label className="min-w-0 font-semibold">
      {label}
      <input
        {...input}
        {...limits}
        type={type}
        onChange={(change) => onChange(change.target.value)}
        className="field mt-1 w-full font-normal"
      />
    </label>
  )
}
