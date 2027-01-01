import { useState } from 'react'
import { Link, useOutletContext, useParams } from 'react-router'
import {
  canManageProductions,
  canManageTeams,
  departmentNames,
  departments,
  formatRun,
  statusNames,
  useProduction,
  type TeamEntry,
} from '../api/productions'
import { addDays, canManageSchedule, latest, useEvents, wallNow, type ScheduledEvent } from '../api/schedule'
import { Button } from '../components/Button'
import { EventDialog } from '../components/EventDialog'
import { EventForm } from '../components/EventForm'
import { EventList } from '../components/EventList'
import { LoadError } from '../components/LoadError'
import { NoProduction } from '../components/NoProduction'
import { ProductionForm } from '../components/ProductionForm'
import { AddToTeam, EditTeamEntry } from '../components/TeamForm'
import type { CurrentOrganization } from './Organization'

export function Production() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  const { productionId = '' } = useParams()
  const { data, isError, refetch } = useProduction(id, productionId)
  const [open, setOpen] = useState<'edit' | 'add' | TeamEntry>()
  const close = () => setOpen(undefined)

  if (isError && !data) return <LoadError message="This production did not load." onRetry={refetch} />
  if (data === undefined) return <p role="status">Loading production…</p>
  if (data === null) return <NoProduction organizationId={id} />

  const { production, team, openTasks } = data
  const editsTeam = canManageTeams(role)
  return (
    <div className="grid gap-10">
      <section aria-labelledby="production">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <h2 id="production" className="min-w-0 text-2xl font-bold break-words">
            {production.title}
          </h2>
          {canManageProductions(role) && (
            <Button look="secondary" onClick={() => setOpen('edit')}>
              Edit production
            </Button>
          )}
        </div>
        <p className="mt-2 text-ink-soft">
          {statusNames[production.status]}, {formatRun(production)}
        </p>
        {production.isYours && <p className="font-semibold text-tape-green">You’re in this</p>}
        {production.description && (
          <p className="mt-4 max-w-prose break-words whitespace-pre-line">{production.description}</p>
        )}
      </section>

      <Upcoming productionId={production.id} />

      <section aria-labelledby="script">
        <h3 id="script" className="text-xl font-bold">
          Script
        </h3>
        <div className="flex flex-wrap gap-x-6">
          <Link to="script" className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
            Open the script
          </Link>
          <Link to="cues" className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
            See the cues
          </Link>
        </div>
      </section>

      <section aria-labelledby="cast">
        <h3 id="cast" className="text-xl font-bold">
          Cast
        </h3>
        <Link to="casting" className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
          See who plays whom, scene by scene
        </Link>
      </section>

      <section aria-labelledby="tasks">
        <h3 id="tasks" className="text-xl font-bold">
          Tasks
        </h3>
        <p className="mt-3">
          {openTasks === 0 ? 'Nothing is waiting to be done.' : `${openTasks} ${openTasks === 1 ? 'task is' : 'tasks are'} not finished.`}
        </p>
        <Link to="tasks" className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
          See the tasks
        </Link>
      </section>

      <section aria-labelledby="team">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <h3 id="team" className="text-xl font-bold">
            Team{' '}
            {production.teamSize > 0 && (
              <span className="font-normal text-ink-soft">
                ({production.teamSize} {production.teamSize === 1 ? 'person' : 'people'})
              </span>
            )}
          </h3>
          {editsTeam && <Button onClick={() => setOpen('add')}>Add to team</Button>}
        </div>
        {team.length === 0 && (
          <p className="mt-3">{editsTeam ? 'Nobody is in the team yet. Add people from your contacts.' : 'Nobody is in the team yet.'}</p>
        )}
        {departments
          .map((department) => ({ department, entries: team.filter((entry) => entry.department === department) }))
          .filter(({ entries }) => entries.length > 0)
          .map(({ department, entries }) => (
            <div key={department} className="mt-6">
              <h4 className="font-bold">{departmentNames[department]}</h4>
              <ul className="mt-1 divide-y divide-line border-y border-line">
                {entries.map((entry) => (
                  <li key={entry.id} className="flex items-center justify-between gap-4 py-2">
                    <div className="min-w-0">
                      <p className="font-semibold break-words">
                        {entry.name} {entry.isYou && <span className="font-normal text-ink-soft">(you)</span>}
                      </p>
                      {entry.jobTitle && <p className="break-words text-ink-soft">{entry.jobTitle}</p>}
                    </div>
                    {editsTeam && (
                      <button
                        type="button"
                        aria-label={`Edit ${entry.name} in ${departmentNames[department]}`}
                        onClick={() => setOpen(entry)}
                        className="min-h-11 min-w-11 shrink-0 font-semibold text-cue underline underline-offset-4"
                      >
                        Edit
                      </button>
                    )}
                  </li>
                ))}
              </ul>
            </div>
          ))}
      </section>

      {open === 'edit' && <ProductionForm organizationId={id} production={production} onClose={close} />}
      {open === 'add' && <AddToTeam organizationId={id} productionId={production.id} onClose={close} />}
      {typeof open === 'object' && (
        <EditTeamEntry organizationId={id} productionId={production.id} entry={open} onClose={close} />
      )}
    </div>
  )
}

const daysAhead = 90
const maxShown = 10

function Upcoming({ productionId }: { productionId: string }) {
  const { id, role, timeZone } = useOutletContext<CurrentOrganization>()
  const now = wallNow(timeZone)
  const today = now.slice(0, 10)
  const { data, isError, refetch } = useEvents(id, today, addDays(today, daysAhead))
  const [open, setOpen] = useState<'add' | ScheduledEvent>()
  const canEdit = canManageSchedule(role)
  const events = data?.filter((event) => event.productionId === productionId && event.endsAt > now)

  return (
    <section aria-labelledby="upcoming">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h3 id="upcoming" className="text-xl font-bold">
          Upcoming
        </h3>
        {canEdit && <Button onClick={() => setOpen('add')}>Schedule event</Button>}
      </div>
      {isError && <LoadError message="The events did not load." onRetry={refetch} />}
      {!events && !isError && <p role="status">Loading events…</p>}
      {events?.length === 0 && <p className="mt-3">Nothing is scheduled in the next {daysAhead} days.</p>}
      {events && events.length > 0 && <EventList events={events.slice(0, maxShown)} onOpen={setOpen} />}
      <Link
        to={`/orgs/${id}/calendar?production=${productionId}`}
        className="mt-2 inline-flex min-h-11 items-center text-cue underline underline-offset-4"
      >
        {events && events.length > maxShown ? `See all ${events.length} in the calendar` : 'See the calendar'}
      </Link>
      {open === 'add' && (
        <EventForm organizationId={id} productionId={productionId} day={today} onClose={() => setOpen(undefined)} />
      )}
      {typeof open === 'object' && (
        <EventDialog organizationId={id} event={latest(data, open)} canEdit={canEdit} onClose={() => setOpen(undefined)} />
      )}
    </section>
  )
}
