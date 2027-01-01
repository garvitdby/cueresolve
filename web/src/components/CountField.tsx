interface Props {
  label: string
  value: number
  min?: number
  max: number
  onChange: (count: number) => void
}

/** Says how many there are, unless there is only one. */
export function CountField({ label, value, min = 1, max, onChange }: Props) {
  return (
    <label className="min-w-0 font-semibold">
      {label} {max > 1 && <span className="font-normal text-ink-soft">(up to {max})</span>}
      <input
        type="number"
        inputMode="numeric"
        min={min}
        max={max}
        required
        value={Number.isNaN(value) ? '' : value}
        onChange={(event) => onChange(event.target.valueAsNumber)}
        className="field mt-1 w-full font-normal tabular-nums"
      />
    </label>
  )
}
