import { describeConflict, type Conflict } from '../api/schedule'

interface Props {
  conflicts: Conflict[]
  reason: string
  onReason: (reason: string) => void
}

/** Who cannot come, and the reason needed to go ahead regardless. Goes inside the form that saves. */
export function ConflictOverride({ conflicts, reason, onReason }: Props) {
  return (
    <div className="grid gap-3 border-l-4 border-danger pl-4">
      <div role="alert" className="break-words">
        <p className="font-semibold text-danger">Not everyone you called is free.</p>
        <ul className="mt-1 list-disc pl-5">
          {conflicts.map((conflict, index) => (
            <li key={index}>{describeConflict(conflict)}</li>
          ))}
        </ul>
      </div>
      <OverrideReason reason={reason} onReason={onReason} />
    </div>
  )
}

export function OverrideReason({ reason, onReason }: Omit<Props, 'conflicts'>) {
  return (
    <div>
      <label className="font-semibold">
        Reason for going ahead
        <textarea
          value={reason}
          onChange={(event) => onReason(event.target.value)}
          required
          maxLength={500}
          rows={2}
          placeholder="Ravi agreed to come late"
          className="field mt-1 w-full py-2 font-normal"
        />
      </label>
      <p className="text-ink-soft">Only admins, production managers and stage managers can read this.</p>
    </div>
  )
}
