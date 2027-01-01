import { useState } from 'react'
import { api } from '../api/client'
import { canManageInventory, inventoryKey, type Item } from '../api/inventory'
import { canLendItems, describeBorrower, describePast, describeReservation, useItemLending, type Loan } from '../api/lending'
import type { CurrentOrganization } from '../pages/Organization'
import { Button } from './Button'
import { ConfirmDialog } from './ConfirmDialog'
import { LendForm } from './LendForm'
import { LoadError } from './LoadError'
import { LoanRow } from './LoanRow'
import { ReserveForm } from './ReserveForm'
import { TakeBackForm } from './TakeBackForm'
import { useSave } from './useSave'

type Open = { form: 'lend' | 'reserve' } | { form: 'back'; loan: Loan } | { form: 'remove'; id: string; text: string }

/** Where the pieces of an item are, who needs them next, and where they have been. */
export function ItemLending({ organization, item }: { organization: CurrentOrganization; item: Item }) {
  const { id, role } = organization
  const { data, isError, refetch } = useItemLending(id, item.id)
  const [open, setOpen] = useState<Open>()
  const close = () => setOpen(undefined)
  const canLend = canLendItems(role)
  const canReserve = canManageInventory(role)
  const here = item.count - item.out

  return (
    <section aria-labelledby="lending" className="mt-8">
      <h3 id="lending" className="text-xl font-bold">
        Where it is
      </h3>
      <p className="mt-1 tabular-nums">
        {here} here, {item.out} out
      </p>
      {!item.isRetired && (canLend || canReserve) && (
        <div className="mt-3 flex flex-wrap gap-3">
          {canLend && here > 0 && <Button onClick={() => setOpen({ form: 'lend' })}>Lend</Button>}
          {canReserve && (
            <Button look="secondary" onClick={() => setOpen({ form: 'reserve' })}>
              Reserve
            </Button>
          )}
        </div>
      )}
      {isError && !data && <LoadError message="Who has it did not load." onRetry={refetch} />}
      {!data && !isError && <p role="status">Loading who has it…</p>}
      {data && data.out.length > 0 && (
        <>
          <h4 className="mt-5 font-bold">Out now</h4>
          <ul className="mt-1 divide-y divide-line border-y border-line">
            {data.out.map((loan) => (
              <LoanRow
                key={loan.id}
                loan={loan}
                title={`${loan.count} out${describeBorrower(loan) && ` with ${describeBorrower(loan)}`}`}
                onTakeBack={canLend ? () => setOpen({ form: 'back', loan }) : undefined}
                itemName={item.name}
              />
            ))}
          </ul>
        </>
      )}
      {data && data.reservations.length > 0 && (
        <>
          <h4 className="mt-5 font-bold">Reserved</h4>
          <ul className="mt-1 divide-y divide-line border-y border-line">
            {data.reservations.map((reservation) => {
              const text = describeReservation(reservation)
              return (
                <li key={reservation.id} className="flex items-center justify-between gap-4 py-2">
                  <div className="min-w-0 break-words">
                    <p>{text}</p>
                    {reservation.isShort && <p className="font-semibold text-danger">Not enough for everyone on these days</p>}
                  </div>
                  {canReserve && (
                    <button
                      type="button"
                      aria-label={`Remove the reservation: ${text}`}
                      onClick={() => setOpen({ form: 'remove', id: reservation.id, text })}
                      className="min-h-11 shrink-0 font-semibold text-cue underline underline-offset-4"
                    >
                      Remove
                    </button>
                  )}
                </li>
              )
            })}
          </ul>
        </>
      )}
      {data && data.past.length > 0 && (
        <details className="mt-5">
          <summary className="min-h-11 cursor-pointer content-center font-bold">Where it has been</summary>
          <ul className="mt-1 divide-y divide-line border-y border-line">
            {data.past.map((loan) => (
              <li key={loan.id} className="py-2 break-words">
                <p className="font-semibold">
                  {loan.count} {describeBorrower(loan) ? `with ${describeBorrower(loan)}` : 'with someone who was deleted'}
                </p>
                <p className="text-ink-soft">{describePast(loan)}</p>
                {[loan.noteOut, loan.noteBack].map((note, index) => note && <p key={index} className="whitespace-pre-line">{note}</p>)}
              </li>
            ))}
          </ul>
        </details>
      )}
      {open?.form === 'lend' && <LendForm organization={organization} item={item} onClose={close} />}
      {open?.form === 'reserve' && <ReserveForm organization={organization} item={item} onClose={close} />}
      {open?.form === 'back' && <TakeBackForm organizationId={id} item={item} loan={open.loan} onClose={close} />}
      {open?.form === 'remove' && <RemoveReservation organizationId={id} itemId={item.id} {...open} onClose={close} />}
    </section>
  )
}

interface RemoveProps {
  organizationId: string
  itemId: string
  id: string
  text: string
  onClose: () => void
}

function RemoveReservation({ organizationId, itemId, id, text, onClose }: RemoveProps) {
  const remove = useSave(inventoryKey(organizationId), onClose, () =>
    api.DELETE('/api/orgs/{organizationId}/inventory/{itemId}/reservations/{reservationId}', {
      params: { path: { organizationId, itemId, reservationId: id } },
    }),
  )
  return (
    <ConfirmDialog
      title="Remove this reservation?"
      action="Remove"
      isDanger
      isPending={remove.isPending}
      error={remove.error?.message}
      onConfirm={() => remove.mutate()}
      onClose={remove.close}
    >
      <p>{text}</p>
    </ConfirmDialog>
  )
}
