import type { Production } from '../api/productions'

interface Props {
  label: string
  /** What it says while none is chosen. */
  none: string
  value: string
  onChange: (productionId: string) => void
  /** Left out while they load. */
  productions?: Production[]
  required?: boolean
}

export function ProductionSelect({ label, none, value, onChange, productions, required }: Props) {
  return (
    <div>
      <label className="font-semibold">
        {label}
        <select value={value} onChange={(event) => onChange(event.target.value)} required={required} className="field mt-1 w-full font-normal">
          <option value="">{productions ? none : 'Loading productions…'}</option>
          {productions?.map(({ id, title }) => (
            <option key={id} value={id}>
              {title}
            </option>
          ))}
        </select>
      </label>
      {required && productions?.length === 0 && <p className="text-ink-soft">No production is in progress.</p>}
    </div>
  )
}
