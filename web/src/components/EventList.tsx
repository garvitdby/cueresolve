import { ownCallTime } from '../api/sceneCalls'
import { eventTypeNames, formatDay, formatTimes, isCalled, type ScheduledEvent } from '../api/schedule'

interface Props {
  events: ScheduledEvent[]
  /** All of them are your calls, so say which production instead. */
  isOwn?: boolean
  onOpen: (event: ScheduledEvent) => void
}

export function EventList({ events, isOwn, onOpen }: Props) {
  return (
    <ul className="mt-3 divide-y divide-line border-y border-line">
      {events.map((event) => (
        <li key={event.id}>
          <button type="button" onClick={() => onOpen(event)} className="block min-h-11 w-full py-3 text-left">
            <span className="block font-semibold break-words">
              {event.isCancelled && 'Cancelled: '}
              <span className={event.isCancelled ? 'line-through' : ''}>
                {isOwn && `${event.productionTitle}, `}
                {eventTypeNames[event.type]}
                {event.title && `, ${event.title}`}
              </span>
            </span>
            <span className="block break-words text-ink-soft">
              {formatDay(event.startsAt)}, {formatTimes(event)}
              {event.venueName && `, ${event.venueName}`}
            </span>
            {!event.isCancelled && (isOwn ? ownCallTime(event) : isCalled(event)) && (
              <span className="block font-semibold text-tape-green">
                You’re called{ownCallTime(event) && ` at ${ownCallTime(event)}`}
              </span>
            )}
            {!!event.conflicts?.length && (
              <span className="block font-semibold break-words text-danger">
                {event.conflicts.length === 1 ? '1 conflict' : `${event.conflicts.length} conflicts`}
              </span>
            )}
          </button>
        </li>
      ))}
    </ul>
  )
}
