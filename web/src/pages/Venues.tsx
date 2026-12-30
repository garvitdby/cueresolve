import { useState } from 'react'
import { Link, useOutletContext } from 'react-router'
import { canManageSchedule, useVenues, type Venue } from '../api/schedule'
import { Button } from '../components/Button'
import { LoadError } from '../components/LoadError'
import { VenueForm } from '../components/VenueForm'
import type { CurrentOrganization } from './Organization'

export function Venues() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  const { data, isError, refetch } = useVenues(id)
  const [open, setOpen] = useState<'add' | Venue>()
  const canEdit = canManageSchedule(role)

  if (isError && !data) return <LoadError message="The venues did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading venues…</p>
  return (
    <section aria-labelledby="venues">
      <Link to={`/orgs/${id}/calendar`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
        Back to the calendar
      </Link>
      <div className="mt-2 flex flex-wrap items-center justify-between gap-3">
        <h2 id="venues" className="text-xl font-bold">
          Venues
        </h2>
        {canEdit && <Button onClick={() => setOpen('add')}>Add venue</Button>}
      </div>
      {data.length === 0 ? (
        <p className="mt-3">
          {canEdit
            ? 'No venues yet. Add the places you rehearse and perform in, so nobody can book one twice.'
            : 'No venues yet.'}
        </p>
      ) : (
        <ul className="mt-3 divide-y divide-line border-y border-line">
          {data.map((venue) => (
            <li key={venue.id} className="flex items-start justify-between gap-4 py-3">
              <div className="min-w-0 break-words whitespace-pre-line">
                <p className="font-semibold">{venue.name}</p>
                {venue.address && <p>{venue.address}</p>}
                {venue.note && <p className="text-ink-soft">{venue.note}</p>}
              </div>
              {canEdit && (
                <button
                  type="button"
                  aria-label={`Edit ${venue.name}`}
                  onClick={() => setOpen(venue)}
                  className="min-h-11 min-w-11 shrink-0 font-semibold text-cue underline underline-offset-4"
                >
                  Edit
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
      {open && (
        <VenueForm organizationId={id} venue={open === 'add' ? undefined : open} onClose={() => setOpen(undefined)} />
      )}
    </section>
  )
}
