import type { ReactNode } from 'react'
import { describeReturn, type Loan } from '../api/lending'
import { Button } from './Button'

interface Props {
  loan: Loan
  title: ReactNode
  itemName: string
  children?: ReactNode
  /** Left out for members who cannot lend. */
  onTakeBack?: () => void
}

export function LoanRow({ loan, title, itemName, children, onTakeBack }: Props) {
  return (
    <li className="flex items-center justify-between gap-4 py-3">
      <div className="min-w-0 break-words">
        <p className="font-semibold">{title}</p>
        {children}
        <p className={loan.isOverdue ? 'font-semibold text-danger' : 'text-ink-soft'}>{describeReturn(loan)}</p>
        {loan.note && <p className="whitespace-pre-line">{loan.note}</p>}
      </div>
      {onTakeBack && (
        <Button look="secondary" onClick={onTakeBack} aria-label={`Take back ${itemName}`} className="shrink-0">
          Take back
        </Button>
      )}
    </li>
  )
}
