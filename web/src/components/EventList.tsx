import { eventTypeNames, formatDay, formatTimes, type ScheduledEvent } from '../api/schedule'

export function EventList({ events, onOpen }: { events: ScheduledEvent[]; onOpen: (event: ScheduledEvent) => void }) {
  return (
    <ul className="mt-3 divide-y divide-line border-y border-line">
      {events.map((event) => (
        <li key={event.id}>
          <button type="button" onClick={() => onOpen(event)} className="block min-h-11 w-full py-3 text-left">
            <span className="block font-semibold break-words">
              {event.isCancelled && 'Cancelled: '}
              <span className={event.isCancelled ? 'line-through' : ''}>
                {eventTypeNames[event.type]}
                {event.title && `, ${event.title}`}
              </span>
            </span>
            <span className="block break-words text-ink-soft">
              {formatDay(event.startsAt)}, {formatTimes(event)}
              {event.venueName && `, ${event.venueName}`}
            </span>
          </button>
        </li>
      ))}
    </ul>
  )
}
