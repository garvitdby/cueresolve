import { useState } from 'react'
import { Link, useOutletContext } from 'react-router'
import { canLendItems, describeBorrower, useItemsOut } from '../api/lending'
import { LoadError } from '../components/LoadError'
import { LoanRow } from '../components/LoanRow'
import { TakeBackForm } from '../components/TakeBackForm'
import type { CurrentOrganization } from './Organization'

export function ItemsOut() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  return (
    <section aria-labelledby="out">
      <Link to={`/orgs/${id}/inventory`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
        Back to the inventory
      </Link>
      <h2 id="out" className="mt-2 text-xl font-bold">
        Out now
      </h2>
      {canLendItems(role) ? <List organizationId={id} /> : <p className="mt-3">Only crew and managers can see who has what.</p>}
    </section>
  )
}

function List({ organizationId }: { organizationId: string }) {
  const { data, isError, refetch } = useItemsOut(organizationId)
  const [open, setOpen] = useState<NonNullable<typeof data>[number]>()
  if (isError && !data) return <LoadError message="What is out did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading what is out…</p>

  const overdue = data.filter(({ loan }) => loan.isOverdue).length
  return (
    <>
      <p role="status" className="mt-3 text-ink-soft">
        {data.length === 0 ? 'Everything is here.' : overdue > 0 ? `${overdue} of ${data.length} overdue` : `${data.length} in total, nothing overdue`}
      </p>
      {data.length > 0 && (
        <ul className="mt-2 divide-y divide-line border-y border-line">
          {data.map((entry) => (
            <LoanRow
              key={entry.loan.id}
              loan={entry.loan}
              itemName={entry.itemName}
              title={
                <Link to={`/orgs/${organizationId}/inventory/${entry.itemId}`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
                  {entry.loan.count > 1 && `${entry.loan.count} × `}
                  {entry.itemName}
                </Link>
              }
              onTakeBack={() => setOpen(entry)}
            >
              <p>{describeBorrower(entry.loan)}</p>
              {entry.place && <p className="text-ink-soft">Kept in: {entry.place}</p>}
            </LoanRow>
          ))}
        </ul>
      )}
      {open && (
        <TakeBackForm
          organizationId={organizationId}
          item={{ id: open.itemId, name: open.itemName }}
          loan={open.loan}
          onClose={() => setOpen(undefined)}
        />
      )}
    </>
  )
}
