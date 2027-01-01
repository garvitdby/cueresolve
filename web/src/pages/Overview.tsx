import { useQuery } from '@tanstack/react-query'
import { useState, type ReactNode } from 'react'
import { Link, useOutletContext } from 'react-router'
import { api } from '../api/client'
import { canManageContacts, canManageInvites, canViewActivity } from '../api/organizations'
import { canManageProductions, splitProductions, useProductions } from '../api/productions'
import { canManageSchedule, latest, useMySchedule, wallNow, type ScheduledEvent } from '../api/schedule'
import type { components } from '../api/schema'
import { ActivityList } from '../components/ActivityList'
import { EventDialog } from '../components/EventDialog'
import { EventList } from '../components/EventList'
import { LoadError } from '../components/LoadError'
import { OwnTasks } from '../components/OwnTasks'
import { ProductionList } from '../components/ProductionList'
import type { CurrentOrganization } from './Organization'

type OverviewData = components['schemas']['OverviewResponse']

export function Overview() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  const { data, isError, refetch } = useQuery({
    queryKey: ['organizations', id, 'overview'],
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/overview', { params: { path: { organizationId: id } } })
      if (!data) throw new Error('Could not load the overview')
      return data
    },
  })

  // A failed refresh must not close a form that is open further down.
  if (isError && !data) return <LoadError message="The overview did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading overview…</p>
  return (
    <div className="grid gap-10">
      <OwnEvents />
      <OwnTasks key={id} organizationId={id} timeZone={data.timeZone} />
      <Counts data={data} />
      <NextSteps data={data} role={role} />
      {data.productions > 0 && <CurrentProductions organizationId={id} />}
      {canViewActivity(role) && <ActivityList organizationId={id} timeZone={data.timeZone} />}
    </div>
  )
}

const nextShown = 3

function OwnEvents() {
  const { id, role, timeZone } = useOutletContext<CurrentOrganization>()
  const { data, isError, refetch } = useMySchedule(id)
  const [open, setOpen] = useState<ScheduledEvent>()
  const now = wallNow(timeZone)
  // Cancelled ones would push out what someone still has to come to. My schedule shows them.
  const events = data?.events.filter(({ endsAt, isCancelled }) => endsAt > now && !isCancelled)
  return (
    <>
      {isError && !data && <LoadError message="Your next events did not load." onRetry={refetch} />}
      {!!events?.length && (
        <section aria-labelledby="own-events">
          <h2 id="own-events" className="text-xl font-bold">
            Your next events
          </h2>
          <EventList events={events.slice(0, nextShown)} isOwn onOpen={setOpen} />
          <Link to="calendar/mine" className="mt-2 inline-flex min-h-11 items-center text-cue underline underline-offset-4">
            See my schedule
          </Link>
        </section>
      )}
      {/* Outside the list, so a form stays open when the list empties. */}
      {open && (
        <EventDialog organizationId={id} event={latest(data?.events, open)} canEdit={canManageSchedule(role)} onClose={() => setOpen(undefined)} />
      )}
    </>
  )
}

function CurrentProductions({ organizationId }: { organizationId: string }) {
  const { data, isError, refetch } = useProductions(organizationId)
  if (isError) return <LoadError message="The productions did not load." onRetry={refetch} />
  const current = data && splitProductions(data).current
  if (!current?.length) return null
  return (
    <section aria-labelledby="current-productions">
      <h2 id="current-productions" className="text-xl font-bold">
        Current productions
      </h2>
      <ProductionList organizationId={organizationId} productions={current} />
    </section>
  )
}

function Counts({ data }: { data: OverviewData }) {
  const counts = [
    { label: 'Members', value: data.members },
    { label: 'Productions', value: data.productions },
    { label: 'Contacts', value: data.contacts },
    { label: 'Contacts not joined yet', value: data.contactsNotJoined },
    { label: 'Active invite links', value: data.activeInvites },
  ].filter(({ value }) => value !== null)
  return (
    <section aria-label="In numbers">
      <dl className="grid grid-cols-2 gap-x-6 gap-y-5 sm:flex sm:gap-x-12">
        {counts.map(({ label, value }) => (
          <div key={label} className="flex flex-col-reverse justify-end">
            <dt className="text-ink-soft">{label}</dt>
            <dd className="text-3xl font-bold tabular-nums">{value}</dd>
          </div>
        ))}
      </dl>
    </section>
  )
}

function NextSteps({ data, role }: { data: OverviewData; role: CurrentOrganization['role'] }) {
  const steps: { title: string; text: ReactNode }[] = []
  if (canManageContacts(role) && data.contacts === 1 && data.contactsNotJoined === 0) {
    steps.push({
      title: 'Add your group',
      text: (
        <>
          <StepLink to="contacts/import">Import a spreadsheet</StepLink> or{' '}
          <StepLink to="contacts">add people one by one</StepLink>.
        </>
      ),
    })
  }
  if (canManageInvites(role) && data.members === 1 && data.activeInvites === 0) {
    steps.push({
      title: 'Invite people',
      text: (
        <>
          <StepLink to="people">Create an invite link</StepLink> and share it with your group.
        </>
      ),
    })
  }
  if (canManageProductions(role) && data.productions === 0) {
    steps.push({
      title: 'Create your first production',
      text: (
        <>
          <StepLink to="productions">Add a production</StepLink>, then build its team from your contacts.
        </>
      ),
    })
  }
  if (!data.hasOwnPhone) {
    steps.push({
      title: 'Add your phone number',
      text: canManageContacts(role) ? (
        <>
          <StepLink to="contacts">Edit your own contact</StepLink>, so your group can reach you.
        </>
      ) : (
        'Ask an admin or production manager to record it, so your group can reach you.'
      ),
    })
  }

  if (steps.length === 0) return null
  return (
    <section aria-labelledby="next-steps">
      <h2 id="next-steps" className="text-xl font-bold">
        Next steps
      </h2>
      <ul className="mt-3 divide-y divide-line border-y border-line">
        {steps.map(({ title, text }) => (
          <li key={title} className="py-3">
            <p className="font-semibold">{title}</p>
            <p>{text}</p>
          </li>
        ))}
      </ul>
    </section>
  )
}

function StepLink({ to, children }: { to: string; children: string }) {
  return (
    <Link to={to} className="text-cue underline underline-offset-4">
      {children}
    </Link>
  )
}
