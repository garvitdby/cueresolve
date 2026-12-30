import FullCalendar from '@fullcalendar/react'
import dayGridPlugin from '@fullcalendar/react/daygrid'
import listPlugin from '@fullcalendar/react/list'
import classicTheme from '@fullcalendar/react/themes/classic'
import timeGridPlugin from '@fullcalendar/react/timegrid'
import '@fullcalendar/react/skeleton.css'
import '@fullcalendar/react/themes/classic/palette.css'
import '@fullcalendar/react/themes/classic/theme.css'
import { useMemo, useState } from 'react'
import { Link, useOutletContext, useSearchParams } from 'react-router'
import { useProductions } from '../api/productions'
import {
  addDays,
  canManageSchedule,
  eventTypeNames,
  eventTypes,
  isCalled,
  useEvents,
  useVenues,
  wallNow,
  type EventType,
  type ScheduledEvent,
} from '../api/schedule'
import { Button } from '../components/Button'
import { EventDialog } from '../components/EventDialog'
import { EventForm } from '../components/EventForm'
import { LoadError } from '../components/LoadError'
import './Calendar.css'
import type { CurrentOrganization } from './Organization'

const plugins = [classicTheme, dayGridPlugin, timeGridPlugin, listPlugin]
const buttons = {
  today: { text: 'Today' },
  dayGridMonth: { text: 'Month' },
  timeGridWeek: { text: 'Week' },
  listMonth: { text: 'List' },
}
// Dark enough for white text. The type is also written out, so nobody has to tell the colours apart.
const colors: Record<EventType, string> = {
  Rehearsal: 'var(--color-cue)',
  Performance: 'var(--color-danger)',
  WorkCall: '#1d7049',
}
const isPhone = () => window.matchMedia('(max-width: 639px)').matches

export function Calendar() {
  const { id, role, timeZone } = useOutletContext<CurrentOrganization>()
  const today = wallNow(timeZone).slice(0, 10)
  const [range, setRange] = useState(() => ({ from: `${today.slice(0, 7)}-01`, to: addDays(`${today.slice(0, 7)}-01`, 31) }))
  const [view, setView] = useState(() => (isPhone() ? 'listMonth' : 'dayGridMonth'))
  const [filters, setFilters] = useSearchParams()
  const [open, setOpen] = useState<'add' | ScheduledEvent>()
  const events = useEvents(id, range.from, range.to)
  const productions = useProductions(id)
  const venues = useVenues(id)
  const canEdit = canManageSchedule(role)

  // A link can name something deleted since. That must not hide every event behind a filter that reads "All".
  const filter = (name: string, options?: string[]) => {
    const value = filters.get(name) ?? ''
    return !options || options.includes(value) ? value : ''
  }
  const production = filter('production', productions.data?.map((option) => option.id))
  const type = filter('type', eventTypes)
  const venue = filter('venue', venues.data?.map((option) => option.id))
  const shown = useMemo(
    () =>
      (events.data ?? []).filter(
        (event) =>
          (!production || event.productionId === production) &&
          (!type || event.type === type) &&
          (!venue || event.venueId === venue),
      ),
    [events.data, production, type, venue],
  )
  const entries = useMemo(
    () =>
      shown.map((event) => ({
        id: event.id,
        title: [event.productionTitle, eventTypeNames[event.type], event.title].filter(Boolean).join(', '),
        // Clock times of the organization, given to a calendar that runs in UTC, so the device cannot move them.
        start: `${event.startsAt}Z`,
        end: `${event.endsAt}Z`,
        color: colors[event.type],
        contrastColor: 'white',
        className: event.isCancelled ? 'event event-cancelled' : 'event',
        extendedProps: {
          isCancelled: event.isCancelled,
          venueName: event.venueName,
          marks: [isCalled(event) && !event.isCancelled && 'You’re called', !!event.conflicts?.length && 'Conflict'].filter(Boolean),
        },
      })),
    [shown],
  )
  // Until these days have loaded, an empty list does not mean a free evening.
  const noEventsText =
    !events.data || events.isPlaceholderData
      ? events.isError
        ? 'The events did not load.'
        : 'Loading…'
      : events.data.length > 0
        ? 'Nothing matches these filters.'
        : 'Nothing scheduled.'
  const setFilter = (name: string, value: string) =>
    setFilters(
      (previous) => {
        const next = new URLSearchParams(previous)
        if (value) next.set(name, value)
        else next.delete(name)
        return next
      },
      { replace: true },
    )

  return (
    <section aria-labelledby="calendar">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 id="calendar" className="text-xl font-bold">
          Calendar
        </h2>
        <div className="flex flex-wrap items-center gap-x-5 gap-y-2">
          <Link to="mine" className="inline-flex min-h-11 items-center font-semibold text-cue underline underline-offset-4">
            My schedule
          </Link>
          <Link
            to="availability"
            className="inline-flex min-h-11 items-center font-semibold text-cue underline underline-offset-4"
          >
            Unavailable dates
          </Link>
          <Link to="venues" className="inline-flex min-h-11 items-center font-semibold text-cue underline underline-offset-4">
            Venues
          </Link>
          {canEdit && <Button onClick={() => setOpen('add')}>Schedule event</Button>}
        </div>
      </div>

      <div className="mt-4 grid grid-cols-2 gap-3 *:first:col-span-2 sm:grid-cols-3 sm:*:first:col-span-1">
        <Filter
          label="Production"
          value={production}
          onChange={(value) => setFilter('production', value)}
          options={(productions.data ?? []).map(({ id, title }) => [id, title])}
        />
        <Filter
          label="Type"
          value={type}
          onChange={(value) => setFilter('type', value)}
          options={eventTypes.map((option) => [option, eventTypeNames[option]])}
        />
        <Filter
          label="Venue"
          value={venue}
          onChange={(value) => setFilter('venue', value)}
          options={(venues.data ?? []).map(({ id, name }) => [id, name])}
        />
      </div>

      {events.isError && (
        <div className="mt-4">
          <LoadError message="The events did not load." onRetry={events.refetch} />
        </div>
      )}
      <p role="status" className="mt-4 min-h-6 text-ink-soft">
        {events.isFetching && 'Loading events…'}
      </p>
      <div className="calendar">
        <FullCalendar
          plugins={plugins}
          initialView={view}
          headerToolbar={{ start: 'title', end: 'today prev,next dayGridMonth,timeGridWeek,listMonth' }}
          buttons={buttons}
          timeZone="UTC"
          now={() => `${wallNow(timeZone)}Z`}
          locale="en-IN"
          firstDay={1}
          // A week scrolls inside the page, starting in the morning. The other views are as long as they need to be.
          height={view === 'timeGridWeek' ? 700 : 'auto'}
          scrollTime="10:00:00"
          slotEventOverlap={false}
          // Something that ends in the small hours belongs to the day it started.
          nextDayThreshold="06:00:00"
          allDaySlot={false}
          nowIndicator
          dayMaxEvents={4}
          eventInteractive
          eventDisplay="block"
          eventTimeFormat={{ hour: 'numeric', minute: '2-digit' }}
          noEventsText={noEventsText}
          events={entries}
          eventContent={({ event, timeText }) => (
            <span>
              <span className="font-semibold">{timeText} </span>
              {event.extendedProps.isCancelled && 'Cancelled: '}
              <span className="event-title">{event.title}</span>
              {event.extendedProps.venueName && <span>, {event.extendedProps.venueName}</span>}
              {event.extendedProps.marks.map((mark: string) => (
                <span key={mark} className="block font-semibold">
                  {mark}
                </span>
              ))}
            </span>
          )}
          datesSet={({ startStr, endStr, view }) => {
            setRange({ from: startStr.slice(0, 10), to: endStr.slice(0, 10) })
            setView(view.type)
          }}
          eventClick={({ event }) => setOpen(shown.find(({ id }) => id === event.id))}
        />
      </div>

      {open === 'add' && (
        <EventForm organizationId={id} productionId={production} day={today} onClose={() => setOpen(undefined)} />
      )}
      {typeof open === 'object' && (
        <EventDialog organizationId={id} event={open} canEdit={canEdit} onClose={() => setOpen(undefined)} />
      )}
    </section>
  )
}

interface FilterProps {
  label: string
  value: string
  onChange: (value: string) => void
  options: (readonly [string, string])[]
}

function Filter({ label, value, onChange, options }: FilterProps) {
  return (
    <label className="min-w-0 font-semibold">
      {label}
      <select value={value} onChange={(event) => onChange(event.target.value)} className="field mt-1 w-full font-normal">
        <option value="">All</option>
        {options.map(([option, name]) => (
          <option key={option} value={option}>
            {name}
          </option>
        ))}
      </select>
    </label>
  )
}
