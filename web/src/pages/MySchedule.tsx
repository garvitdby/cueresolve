import { useState } from 'react'
import { Link, useOutletContext } from 'react-router'
import { canManageSchedule, groupByMonth, latest, useMySchedule, type ScheduledEvent } from '../api/schedule'
import { EventDialog } from '../components/EventDialog'
import { EventList } from '../components/EventList'
import { LoadError } from '../components/LoadError'
import { PhoneCalendar } from '../components/PhoneCalendar'
import type { CurrentOrganization } from './Organization'

export function MySchedule() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  const { data, isError, refetch } = useMySchedule(id)
  const [open, setOpen] = useState<ScheduledEvent>()

  return (
    <section aria-labelledby="my-schedule">
      <Link to={`/orgs/${id}/calendar`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
        Back to the calendar
      </Link>
      <h2 id="my-schedule" className="mt-2 text-xl font-bold">
        My schedule
      </h2>
      <p className="mt-3 max-w-prose">What you are called to, from today on.</p>
      {isError && <LoadError message="Your schedule did not load." onRetry={refetch} />}
      {!data && !isError && (
        <p role="status" className="mt-4">
          Loading your schedule…
        </p>
      )}
      {data?.events.length === 0 && <p className="mt-4">You are not called to anything yet.</p>}
      {data &&
        groupByMonth(data.events).map(({ month, events }) => (
          <div key={month} className="mt-6">
            <h3 className="font-bold">{month}</h3>
            <EventList events={events} isOwn onOpen={setOpen} />
          </div>
        ))}
      {data?.hasMore && (
        <p className="mt-4">These are your next {data.events.length} events. Later ones are in the calendar.</p>
      )}
      <PhoneCalendar organizationId={id} />
      {open && (
        <EventDialog
          organizationId={id}
          event={latest(data?.events, open)}
          canEdit={canManageSchedule(role)}
          onClose={() => setOpen(undefined)}
        />
      )}
    </section>
  )
}
