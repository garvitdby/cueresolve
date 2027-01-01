import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router'
import { countReplies } from '../api/callSheets'
import { api } from '../api/client'
import { sceneName } from '../api/casting'
import { failure } from '../api/organizations'
import {
  ConflictError,
  describeConflict,
  eventFailure,
  eventTypeNames,
  formatDay,
  formatTimeOn,
  formatTimes,
  useVenues,
  type ScheduledEvent,
} from '../api/schedule'
import { Button } from './Button'
import { ConflictOverride } from './ConflictOverride'
import { ConfirmDialog } from './ConfirmDialog'
import { Dialog } from './Dialog'
import { EventForm } from './EventForm'
import { OwnReply } from './OwnReply'

interface Props {
  organizationId: string
  /** Pass the newest copy, so that an answer is for what is shown. */
  event: ScheduledEvent
  canEdit: boolean
  onClose: () => void
}

/** Everything about one event, and what editors can do with it. */
export function EventDialog({ organizationId, event, canEdit, onClose }: Props) {
  const [step, setStep] = useState<'details' | 'delete'>('details')
  // The form keeps the event it was opened with, even when a newer one arrives.
  const [editing, setEditing] = useState<ScheduledEvent>()
  const [reason, setReason] = useState(event.overrideReason ?? '')
  const venue = useVenues(organizationId).data?.find(({ id }) => id === event.venueId)
  const queryClient = useQueryClient()
  const path = { organizationId, eventId: event.id }
  const onSuccess = async () => {
    await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
    onClose()
  }

  const toggle = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.PUT('/api/orgs/{organizationId}/events/{eventId}/cancellation', {
        params: { path },
        body: {
          isCancelled: !event.isCancelled,
          overrideReason: toggle.error instanceof ConflictError ? reason : null,
        },
      })
      if (!response.ok) throw eventFailure(error, 'The event was not changed. Please try again.')
    },
    onSuccess,
  })
  const remove = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.DELETE('/api/orgs/{organizationId}/events/{eventId}', { params: { path } })
      if (!response.ok) throw failure(error, 'The event was not deleted. Please try again.')
    },
    onSuccess,
  })

  if (toggle.error instanceof ConflictError) {
    return (
      <Dialog title="Restore this event?" onClose={onClose}>
        <form
          className="mt-4 grid gap-4"
          onSubmit={(submitted) => {
            submitted.preventDefault()
            toggle.mutate()
          }}
        >
          <ConflictOverride conflicts={toggle.error.conflicts} reason={reason} onReason={setReason} />
          <div className="flex flex-wrap justify-end gap-3">
            <Button look="secondary" onClick={onClose}>
              Keep it cancelled
            </Button>
            <Button type="submit">Restore anyway</Button>
          </div>
        </form>
      </Dialog>
    )
  }
  if (editing) return <EventForm organizationId={organizationId} event={editing} onClose={onClose} />
  if (step === 'delete') {
    return (
      <ConfirmDialog
        title="Delete this event?"
        action="Delete"
        isDanger
        isPending={remove.isPending}
        error={remove.error?.message}
        onConfirm={() => remove.mutate()}
        onClose={onClose}
      >
        <p>It disappears from the calendar for good.</p>
        {event.hasReport && <p className="mt-3 font-semibold">Its attendance and report are deleted with it.</p>}
        {!event.isCancelled && (
          <p className="mt-3">If it was called off, cancel the event instead, so people can see it is not happening.</p>
        )}
      </ConfirmDialog>
    )
  }

  return (
    <Dialog title={event.title ?? eventTypeNames[event.type]} onClose={onClose}>
      {event.isCancelled && <p className="mt-2 font-bold text-danger">Cancelled</p>}
      <dl className="mt-4 grid gap-3 break-words [&_dt]:text-ink-soft">
        <div>
          <dt>What</dt>
          <dd>
            {eventTypeNames[event.type]} for{' '}
            <Link
              to={`/orgs/${organizationId}/productions/${event.productionId}`}
              onClick={onClose}
              className="text-cue underline underline-offset-4"
            >
              {event.productionTitle}
            </Link>
          </dd>
        </div>
        <div>
          <dt>When</dt>
          <dd>
            {formatDay(event.startsAt)}, {formatTimes(event)}
          </dd>
        </div>
        <div>
          <dt>Where</dt>
          <dd>{event.venueName ?? 'Not decided yet'}</dd>
          {venue?.address && <dd className="whitespace-pre-line">{venue.address}</dd>}
          {venue?.note && <dd className="whitespace-pre-line text-ink-soft">{venue.note}</dd>}
        </div>
      </dl>
      {/* Above the list of people, which can be long. */}
      <div className="mt-4 empty:hidden">
        <OwnReply organizationId={organizationId} event={event} />
      </div>
      <dl className="mt-4 grid gap-3 break-words [&_dt]:text-ink-soft">
        {event.scenes.length > 0 && (
          <div>
            <dt>Scenes</dt>
            {event.scenes.map((scene) => (
              <dd key={scene.id}>
                {scene.startsAt && `${formatTimeOn(scene.startsAt, event.startsAt)}: `}
                {sceneName(scene)}
              </dd>
            ))}
          </div>
        )}
        <div>
          <dt>Called</dt>
          <dd>
            {event.called.length === 0
              ? 'Nobody called yet'
              : event.called
                  .map(({ name, isYou, callOffset, startsAt }) => {
                    const notes = [isYou && 'you', callOffset !== null && formatTimeOn(startsAt, event.startsAt)].filter(Boolean)
                    return notes.length > 0 ? `${name} (${notes.join(', ')})` : name
                  })
                  .join(', ')}
          </dd>
          {canEdit && event.called.length > 0 && <dd className="text-ink-soft">{countReplies(event.called)}</dd>}
        </div>
        {event.conflicts && event.conflicts.length > 0 && (
          <div>
            <dt>Conflicts</dt>
            {event.conflicts
              .filter(({ isOverridden }) => !isOverridden)
              .map((conflict, index) => (
                <dd key={index} className="font-semibold text-danger">
                  {describeConflict(conflict)}
                </dd>
              ))}
            {event.conflicts
              .filter(({ isOverridden }) => isOverridden)
              .map((conflict, index) => (
                <dd key={index}>{describeConflict(conflict)}</dd>
              ))}
            {event.overrideReason && <dd className="text-ink-soft">Saved anyway: {event.overrideReason}</dd>}
          </div>
        )}
        {event.note && (
          <div>
            <dt>Note</dt>
            <dd className="whitespace-pre-line">{event.note}</dd>
          </div>
        )}
      </dl>
      <div className="mt-3 flex flex-wrap gap-x-6">
        <Link
          to={`/orgs/${organizationId}/calendar/events/${event.id}`}
          onClick={onClose}
          className="inline-flex min-h-11 items-center text-cue underline underline-offset-4"
        >
          {canEdit ? 'Call sheet, sharing and answers' : 'Call sheet'}
        </Link>
        {event.hasReport !== null && (
          <Link
            to={`/orgs/${organizationId}/calendar/events/${event.id}/report`}
            onClick={onClose}
            className="inline-flex min-h-11 items-center text-cue underline underline-offset-4"
          >
            Attendance and report
          </Link>
        )}
      </div>
      {toggle.isError && (
        <p role="alert" className="mt-4 font-semibold text-danger">
          {toggle.error.message}
        </p>
      )}
      <div className="mt-6 flex flex-wrap justify-end gap-3">
        <Button look="secondary" onClick={onClose}>
          Close
        </Button>
        {canEdit && <Button onClick={() => setEditing(event)}>Edit</Button>}
      </div>
      {canEdit && (
        <div className="mt-5 flex flex-wrap gap-x-6 border-t border-line pt-3">
          <button
            type="button"
            onClick={() => toggle.mutate()}
            disabled={toggle.isPending}
            className="min-h-11 font-semibold text-cue underline underline-offset-4 disabled:opacity-60"
          >
            {event.isCancelled ? 'Restore event' : 'Cancel event'}
          </button>
          <button
            type="button"
            onClick={() => setStep('delete')}
            className="min-h-11 font-semibold text-danger underline underline-offset-4"
          >
            Delete event
          </button>
        </div>
      )}
    </Dialog>
  )
}
