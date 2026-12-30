interface Props {
  type: 'checkbox' | 'radio'
  name?: string
  label: string
  checked: boolean
  onChange: (checked: boolean) => void
}

export function Choice({ label, onChange, ...input }: Props) {
  return (
    <label className="flex min-h-11 items-center gap-3">
      <input {...input} onChange={(change) => onChange(change.target.checked)} className="size-5 shrink-0 accent-cue" />
      {label}
    </label>
  )
}
