import { clockAt, offsetAt, type Offset } from '../api/sceneCalls'

interface Props {
  label: string
  start: string
  end: string
  offset: Offset
  canBeEarly?: boolean
  onChange: (offset: Offset) => void
}

/** A time that moves along when the event does. Empty means the event's start. */
export function TimeOffset({ label, start, end, offset, canBeEarly = false, onChange }: Props) {
  return (
    <input
      type="time"
      aria-label={label}
      value={clockAt(start, offset)}
      disabled={!start || !end}
      onChange={(change) => onChange(offsetAt(start, end, change.target.value, canBeEarly))}
      className="field w-32 shrink-0 font-normal"
    />
  )
}
