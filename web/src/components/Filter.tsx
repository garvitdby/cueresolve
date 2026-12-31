interface Props {
  label: string
  value: string
  onChange: (value: string) => void
  options: (readonly [string, string])[]
}

export function Filter({ label, value, onChange, options }: Props) {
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
