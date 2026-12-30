import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router'
import type { Weekday } from '../api/availability'
import { api } from '../api/client'
import { useOrganizations } from '../api/organizations'
import { canManageProductions, splitProductions, useProductions } from '../api/productions'
import { lastRepeatDay, maxRepeatEvents, repeatDays, weekdayOf } from '../api/repeat'
import {
  ConflictError,
  endsNextDay,
  eventFailure,
  eventTypeNames,
  eventTypes,
  toTimes,
  useVenues,
  type EventType,
  type ScheduledEvent,
} from '../api/schedule'
import { Button } from './Button'
import { CallPicker } from './CallPicker'
import { Choice } from './Choice'
import { ConflictOverride } from './ConflictOverride'
import { Dialog } from './Dialog'
import { LoadError } from './LoadError'
import { RepeatPreview, type RepeatChoices } from './RepeatPreview'
import { WeekdayPicker } from './WeekdayPicker'

interface Props {
  organizationId: string
  /** Left out when scheduling a new one. */
  event?: ScheduledEvent
  /** Chosen at first for a new one. */
  productionId?: string
  day?: string
  onClose: () => void
}

export function EventForm({ organizationId, event, productionId: firstProduction, day: firstDay, onClose }: Props) {
  const productions = useProductions(organizationId)
  const venues = useVenues(organizationId)
  const [productionId, setProductionId] = useState(event?.productionId ?? firstProduction ?? '')
  const [type, setType] = useState<EventType>(event?.type ?? 'Rehearsal')
  const [title, setTitle] = useState(event?.title ?? '')
  const [day, setDay] = useState(event?.startsAt.slice(0, 10) ?? firstDay ?? '')
  const [start, setStart] = useState(event?.startsAt.slice(11, 16) ?? '18:00')
  const [end, setEnd] = useState(event?.endsAt.slice(11, 16) ?? '21:00')
  const [venueId, setVenueId] = useState(event?.venueId ?? '')
  const [note, setNote] = useState(event?.note ?? '')
  const alreadyCalled = event?.called.flatMap(({ contactId }) => contactId ?? []) ?? []
  const [calls, setCalls] = useState(alreadyCalled)
  const callsChanged = [...calls].sort().join() !== [...alreadyCalled].sort().join()
  const [reason, setReason] = useState(event?.overrideReason ?? '')
  const [isRepeating, setIsRepeating] = useState(false)
  const [chosenWeekdays, setWeekdays] = useState<Weekday[]>()
  const [lastDay, setLastDay] = useState('')
  const [isChecking, setIsChecking] = useState(false)
  const [choices, setChoices] = useState<RepeatChoices>({ skipped: [], reason: '' })
  const [repeatId] = useState(() => crypto.randomUUID())
  // Follows the date until someone chooses.
  const weekdays = chosenWeekdays ?? [weekdayOf(day) ?? []].flat()
  const days = isRepeating ? repeatDays(day, lastDay, weekdays) : []
  const queryClient = useQueryClient()
  // Conflicts found for other people or another time say nothing about these.
  const checked = JSON.stringify([productionId, day, start, end, calls])

  const save = useMutation({
    mutationFn: async ({ overrideReason }: { checked: string; overrideReason: string | null }) => {
      const body = {
        productionId,
        type,
        title,
        ...toTimes(day, start, end),
        venueId: venueId || null,
        note,
        // Leaving out an unchanged list keeps someone else's changes to it since this form opened.
        contactIds: event && productionId === event.productionId && !callsChanged ? null : calls,
        overrideReason,
      }
      const { response, error } = event
        ? await api.PUT('/api/orgs/{organizationId}/events/{eventId}', {
            params: { path: { organizationId, eventId: event.id } },
            body,
          })
        : await api.POST('/api/orgs/{organizationId}/events', { params: { path: { organizationId } }, body })
      if (!response.ok) throw eventFailure(error, 'The event was not saved. Please try again.')
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
      onClose()
    },
  })

  const conflicts =
    save.error instanceof ConflictError && save.variables?.checked === checked ? save.error.conflicts : undefined

  const role = useOrganizations().data?.find(({ id }) => id === organizationId)?.role
  const canCreate = role !== undefined && canManageProductions(role)
  const all = productions.data ?? []
  const current = splitProductions(all).current
  // A finished one stays in the list when it is already chosen.
  const chosen = all.filter(({ id }) => id === productionId && !current.some((other) => other.id === id))

  if (isChecking) {
    return (
      <RepeatPreview
        organizationId={organizationId}
        events={{ id: repeatId, productionId, type, title, venueId: venueId || null, note, contactIds: calls }}
        times={days.map((each) => toTimes(each, start, end))}
        choices={choices}
        onChoices={setChoices}
        onBack={() => setIsChecking(false)}
        onClose={onClose}
      />
    )
  }

  return (
    <Dialog title={event ? 'Edit event' : 'Schedule event'} onClose={onClose}>
      {productions.isError && <LoadError message="The productions did not load." onRetry={productions.refetch} />}
      {venues.isError && <LoadError message="The venues did not load." onRetry={venues.refetch} />}
      <form
        className="mt-4 grid gap-4"
        onSubmit={(submitted) => {
          submitted.preventDefault()
          if (isRepeating) setIsChecking(true)
          else save.mutate({ checked, overrideReason: conflicts ? reason : null })
        }}
      >
        <label className="font-semibold">
          Production
          <select
            value={productionId}
            onChange={(change) => {
              setProductionId(change.target.value)
              // Another production has another team.
              setCalls(change.target.value === event?.productionId ? alreadyCalled : [])
            }}
            required
            className="field mt-1 w-full font-normal"
          >
            <option value="">{productions.data ? 'Choose a production' : 'Loading…'}</option>
            {[...chosen, ...current].map(({ id, title }) => (
              <option key={id} value={id}>
                {title}
              </option>
            ))}
          </select>
        </label>
        {productions.data && current.length === 0 && chosen.length === 0 && (
          <p>
            Every event belongs to a production, and none is in progress.{' '}
            {canCreate ? (
              <>
                <Link to={`/orgs/${organizationId}/productions`} className="text-cue underline underline-offset-4">
                  Go to Productions
                </Link>{' '}
                to create one, or to change the status of a finished one.
              </>
            ) : (
              'Ask an admin or production manager to create one.'
            )}
          </p>
        )}
        <label className="font-semibold">
          Type
          <select
            value={type}
            onChange={(change) => setType(change.target.value as EventType)}
            className="field mt-1 w-full font-normal"
          >
            {eventTypes.map((option) => (
              <option key={option} value={option}>
                {eventTypeNames[option]}
              </option>
            ))}
          </select>
        </label>
        <label className="font-semibold">
          Title (optional)
          <input
            value={title}
            onChange={(change) => setTitle(change.target.value)}
            maxLength={200}
            placeholder="Act 1 blocking"
            autoComplete="off"
            className="field mt-1 w-full font-normal"
          />
        </label>
        <label className="min-w-0 font-semibold">
          {isRepeating ? 'First date' : 'Date'}
          <input
            type="date"
            value={day}
            onChange={(change) => setDay(change.target.value)}
            required
            min="2000-01-01"
            max="2099-12-31"
            className="field mt-1 w-full font-normal"
          />
        </label>
        {!event && <Choice type="checkbox" label="Repeat every week" checked={isRepeating} onChange={setIsRepeating} />}
        {isRepeating && (
          <>
            <WeekdayPicker days={weekdays} onChange={setWeekdays} />
            <div>
              <label className="font-semibold">
                Last date
                <input
                  type="date"
                  value={lastDay}
                  onChange={(change) => setLastDay(change.target.value)}
                  required
                  min={day}
                  max={lastRepeatDay(day)}
                  className="field mt-1 w-full font-normal"
                />
              </label>
              <p role="status" className="mt-1 text-ink-soft">
                {!lastDay
                  ? 'Up to 26 weeks after the first date.'
                  : days.length === 0
                    ? 'No dates. Choose other weekdays or a later last date.'
                    : days.length > maxRepeatEvents
                      ? `${days.length} dates. Choose ${maxRepeatEvents} or fewer.`
                      : days.length === 1
                        ? '1 date'
                        : `${days.length} dates`}
              </p>
            </div>
          </>
        )}
        <div>
          <div className="grid grid-cols-2 gap-4">
            <label className="min-w-0 font-semibold">
              Starts
              <input
                type="time"
                value={start}
                onChange={(change) => setStart(change.target.value)}
                required
                className="field mt-1 w-full font-normal"
              />
            </label>
            <label className="min-w-0 font-semibold">
              Ends
              <input
                type="time"
                value={end}
                onChange={(change) => setEnd(change.target.value)}
                required
                className="field mt-1 w-full font-normal"
              />
            </label>
          </div>
          <p role="status" className="mt-1 text-ink-soft empty:hidden">
            {endsNextDay(start, end) && 'Ends the next day.'}
          </p>
        </div>
        <div>
          <label className="font-semibold">
            Venue
            <select
              value={venueId}
              onChange={(change) => setVenueId(change.target.value)}
              className="field mt-1 w-full font-normal"
            >
              <option value="">Not decided yet</option>
              {venues.data?.map(({ id, name }) => (
                <option key={id} value={id}>
                  {name}
                </option>
              ))}
            </select>
          </label>
          {venues.data?.length === 0 && (
            <p className="mt-1">
              <Link to={`/orgs/${organizationId}/calendar/venues`} className="text-cue underline underline-offset-4">
                Add your venues
              </Link>{' '}
              to stop double-bookings.
            </p>
          )}
        </div>
        {productionId && (
          <CallPicker
            key={productionId}
            organizationId={organizationId}
            productionId={productionId}
            called={productionId === event?.productionId ? event.called : []}
            selected={calls}
            onChange={setCalls}
          />
        )}
        <div>
          <label className="font-semibold">
            Note (optional)
            <textarea
              value={note}
              onChange={(change) => setNote(change.target.value)}
              maxLength={2000}
              rows={3}
              className="field mt-1 w-full py-2 font-normal"
            />
          </label>
          <p className="text-ink-soft">Everyone in your organization can read this.</p>
        </div>
        {!isRepeating && conflicts && <ConflictOverride conflicts={conflicts} reason={reason} onReason={setReason} />}
        {!isRepeating && save.isError && !(save.error instanceof ConflictError) && (
          <p role="alert" className="font-semibold break-words text-danger">
            {save.error.message}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button look="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button
            type="submit"
            disabled={save.isPending || (isRepeating && (days.length === 0 || days.length > maxRepeatEvents) && lastDay !== '')}
          >
            {isRepeating ? 'Check dates' : conflicts ? 'Save anyway' : 'Save'}
          </Button>
        </div>
      </form>
    </Dialog>
  )
}
