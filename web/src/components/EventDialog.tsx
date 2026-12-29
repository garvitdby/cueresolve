import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { eventTypeNames, formatDay, formatTimes, useVenues, type ScheduledEvent } from '../api/schedule'
import { Button } from './Button'
import { ConfirmDialog } from './ConfirmDialog'
import { Dialog } from './Dialog'
import { EventForm } from './EventForm'

interface Props {
  organizationId: string
  event: ScheduledEvent
  canEdit: boolean
  onClose: () => void
}

/** Everything about one event, and what editors can do with it. */
export function EventDialog({ organizationId, event, canEdit, onClose }: Props) {
  const [step, setStep] = useState<'details' | 'edit' | 'delete'>('details')
  const venue = useVenues(organizationId).data?.find(({ id }) => id === event.venueId)
  const queryClient = useQueryClient()
  const path = { organizationId, eventId: event.id }
  const onSuccess = async () => {
    await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
    onClose()
  }

  const toggle = useMutation({
    mutationFn: async () => {
      const { productionId, type, title, startsAt, endsAt, venueId, note, isCancelled } = event
      const { response, error } = await api.PUT('/api/orgs/{organizationId}/events/{eventId}', {
        params: { path },
        body: { productionId, type, title, startsAt, endsAt, venueId, note, isCancelled: !isCancelled },
      })
      if (!response.ok) throw failure(error, 'The event was not changed. Please try again.')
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

  if (step === 'edit') return <EventForm organizationId={organizationId} event={event} onClose={onClose} />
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
        {event.note && (
          <div>
            <dt>Note</dt>
            <dd className="whitespace-pre-line">{event.note}</dd>
          </div>
        )}
      </dl>
      {toggle.isError && (
        <p role="alert" className="mt-4 font-semibold text-danger">
          {toggle.error.message}
        </p>
      )}
      <div className="mt-6 flex flex-wrap justify-end gap-3">
        <Button look="secondary" onClick={onClose}>
          Close
        </Button>
        {canEdit && <Button onClick={() => setStep('edit')}>Edit</Button>}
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
