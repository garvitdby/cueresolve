import type { ComponentProps } from 'react'

const looks = {
  primary: 'bg-cue text-white',
  secondary: 'border border-ink-soft bg-sheet text-ink',
  danger: 'bg-danger text-white',
}

export function Button({ look = 'primary', ...props }: ComponentProps<'button'> & { look?: keyof typeof looks }) {
  return (
    <button
      type="button"
      {...props}
      className={`min-h-11 rounded px-4 font-semibold disabled:opacity-60 ${looks[look]} ${props.className ?? ''}`}
    />
  )
}
