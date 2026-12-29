import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useOutletContext } from 'react-router'
import { describeDates, isOver, useUnavailability, type Unavailability } from '../api/availability'
import { api } from '../api/client'
import { useContacts } from '../api/contacts'
import { failure } from '../api/organizations'
import { canManageSchedule, wallNow } from '../api/schedule'
import { Button } from '../components/Button'
import { ConfirmDialog } from '../components/ConfirmDialog'
import { LoadError } from '../components/LoadError'
import { UnavailabilityForm } from '../components/UnavailabilityForm'
import type { CurrentOrganization } from './Organization'

export function Availability() {
  const { id, role, timeZone } = useOutletContext<CurrentOrganization>()
  const [person, setPerson] = useState<{ id: string; name: string }>()
  const [open, setOpen] = useState<'add' | Unavailability>()
  const { data, isError, refetch } = useUnavailability(id, person?.id)
  const today = wallNow(timeZone).slice(0, 10)
  const close = () => setOpen(undefined)

  const current = data?.filter((dates) => !isOver(dates, today))
  const past = data?.filter((dates) => isOver(dates, today)).reverse()
  const list = (entries: Unavailability[]) => (
    <ul className="mt-3 divide-y divide-line border-y border-line">
      {entries.map((dates) => (
        <li key={dates.id} className="flex items-center justify-between gap-4 py-2">
          <div className="min-w-0 break-words">
            <p className="font-semibold">{describeDates(dates)}</p>
            {dates.reason && <p className="text-ink-soft">{dates.reason}</p>}
          </div>
          <button
            type="button"
            aria-label={`Remove ${describeDates(dates)}`}
            onClick={() => setOpen(dates)}
            className="min-h-11 min-w-11 shrink-0 font-semibold text-danger underline underline-offset-4"
          >
            Remove
          </button>
        </li>
      ))}
    </ul>
  )

  return (
    <section aria-labelledby="availability">
      <Link to={`/orgs/${id}/calendar`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
        Back to the calendar
      </Link>
      <div className="mt-2 flex flex-wrap items-center justify-between gap-3">
        <h2 id="availability" className="text-xl font-bold">
          Unavailable dates
        </h2>
        <Button onClick={() => setOpen('add')}>Add dates</Button>
      </div>
      <p className="mt-3 max-w-prose">
        Add the days you cannot come. Admins, production managers and stage managers see the dates but not your reasons. Other
        members see neither.
      </p>
      {canManageSchedule(role) && <PersonPicker organizationId={id} person={person} onChange={setPerson} />}

      {isError && <LoadError message="The dates did not load." onRetry={refetch} />}
      {!data && !isError && (
        <p role="status" className="mt-4">
          Loading dates…
        </p>
      )}
      {current?.length === 0 && <p className="mt-4">No unavailable dates.</p>}
      {current && current.length > 0 && list(current)}
      {past && past.length > 0 && (
        <details className="mt-4">
          <summary className="flex min-h-11 cursor-pointer items-center text-cue underline underline-offset-4">
            Past dates ({past.length})
          </summary>
          {list(past)}
        </details>
      )}

      {open === 'add' && <UnavailabilityForm organizationId={id} person={person} today={today} onClose={close} />}
      {typeof open === 'object' && (
        <RemoveDates organizationId={id} contactId={person?.id} dates={open} onClose={close} />
      )}
    </section>
  )
}

interface PersonPickerProps {
  organizationId: string
  person?: { id: string }
  onChange: (person?: { id: string; name: string }) => void
}

function PersonPicker({ organizationId, person, onChange }: PersonPickerProps) {
  const { data, isError, refetch } = useContacts(organizationId)
  if (isError) return <LoadError message="The contacts did not load." onRetry={refetch} />
  return (
    <label className="mt-4 block max-w-sm font-semibold">
      Whose dates
      <select
        value={person?.id ?? ''}
        onChange={(change) => onChange(data?.find(({ id }) => id === change.target.value))}
        className="field mt-1 w-full font-normal"
      >
        <option value="">My own</option>
        {data?.map(({ id, name }) => (
          <option key={id} value={id}>
            {name}
          </option>
        ))}
      </select>
    </label>
  )
}

interface RemoveDatesProps {
  organizationId: string
  contactId?: string
  dates: Unavailability
  onClose: () => void
}

function RemoveDates({ organizationId, contactId, dates, onClose }: RemoveDatesProps) {
  const queryClient = useQueryClient()
  const remove = useMutation({
    mutationFn: async () => {
      const unavailabilityId = dates.id
      const { response, error } = contactId
        ? await api.DELETE('/api/orgs/{organizationId}/contacts/{contactId}/unavailability/{unavailabilityId}', {
            params: { path: { organizationId, contactId, unavailabilityId } },
          })
        : await api.DELETE('/api/orgs/{organizationId}/unavailability/{unavailabilityId}', {
            params: { path: { organizationId, unavailabilityId } },
          })
      if (!response.ok && response.status !== 404) throw failure(error, 'The dates were not removed. Please try again.')
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
      onClose()
    },
  })
  return (
    <ConfirmDialog
      title="Remove these dates?"
      action="Remove"
      isDanger
      isPending={remove.isPending}
      error={remove.error?.message}
      onConfirm={() => remove.mutate()}
      onClose={onClose}
    >
      <p>{describeDates(dates)}</p>
    </ConfirmDialog>
  )
}
