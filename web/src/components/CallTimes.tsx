import { isPossible, lengthOf, type Call, type Offset, type SceneCall } from '../api/sceneCalls'
import { TimeOffset } from './TimeOffset'

interface Props {
  start: string
  end: string
  calls: Call[]
  /** Who the chosen scenes need. */
  needed: SceneCall[]
  nameOf: (contactId: string) => string
  onTime: (contactId: string, offset: Offset) => void
}

/** When each person is called, and why. */
export function CallTimes({ start, end, calls, needed, nameOf, onTime }: Props) {
  const length = lengthOf(start, end)
  const impossible = calls.filter(({ offset }) => !isPossible(offset, length, true))
  const people = calls.map((call) => ({ ...call, name: nameOf(call.contactId) })).sort((a, b) => a.name.localeCompare(b.name))

  return (
    <div>
      <details>
        <summary className="flex min-h-11 cursor-pointer items-center text-cue underline underline-offset-4">
          Call times
          {calls.some(({ offset }) => offset !== null) && ` (${calls.filter(({ offset }) => offset !== null).length} not at the start)`}
        </summary>
        <p className="text-ink-soft">Leave a time empty to call someone for the start.</p>
        <ul className="mt-1 divide-y divide-line border-y border-line">
          {people.map(({ contactId, name, offset }) => (
            <li key={contactId} className="flex items-center gap-3 py-2">
              <span className="min-w-0 grow break-words">
                {name}
                <span className="block text-ink-soft empty:hidden">
                  {needed.find((call) => call.contactId === contactId)?.reasons.join(', ')}
                </span>
              </span>
              <TimeOffset
                label={`Call time for ${name}`}
                start={start}
                end={end}
                offset={offset}
                canBeEarly
                onChange={(changed) => onTime(contactId, changed)}
              />
            </li>
          ))}
        </ul>
      </details>
      {impossible.length > 0 && (
        <p role="alert" className="font-semibold break-words text-danger">
          Choose a call time during the event, or up to 4 hours before it, for {impossible.map(({ contactId }) => nameOf(contactId)).join(', ')}.
        </p>
      )}
    </div>
  )
}
