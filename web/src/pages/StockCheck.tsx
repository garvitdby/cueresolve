import { useIsMutating, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useNavigate, useOutletContext, useParams } from 'react-router'
import { api } from '../api/client'
import { canManageInventory, describeItem, inventoryKey, useItems, type Item } from '../api/inventory'
import { canLendItems, describeReservation } from '../api/lending'
import { formatDate } from '../api/productions'
import {
  countingKey,
  describeCount,
  nameOf,
  notCounted,
  splitCounts,
  stockChecksKey,
  useStockCheck,
  whyNotCounted,
  type ShortItem,
  type StockCheckDetail,
  type StockCount,
} from '../api/stockChecks'
import { Button } from '../components/Button'
import { ConfirmDialog } from '../components/ConfirmDialog'
import { CountForm } from '../components/CountForm'
import { Dialog } from '../components/Dialog'
import { FoundItem } from '../components/FoundItem'
import { ItemFinder } from '../components/ItemFinder'
import { LoadError } from '../components/LoadError'
import { useSave } from '../components/useSave'
import type { CurrentOrganization } from './Organization'

export function StockCheck() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  return (
    <section aria-labelledby="check">
      <Link to={`/orgs/${id}/inventory/stock-checks`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
        Back to the stock checks
      </Link>
      {canLendItems(role) ? <Check /> : <p className="mt-3">Only crew and managers can do a stock check.</p>}
    </section>
  )
}

function Check() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  const { checkId = '' } = useParams()
  const { data, isError, refetch } = useStockCheck(id, checkId)
  const items = useItems(id)
  const [itemId, setItemId] = useState<string>()
  // Kept here, because accepting takes its own dialog away.
  const [short, setShort] = useState<ShortItem[]>([])
  // Another item opened now would be closed by the answer.
  const isSaving = useIsMutating({ mutationKey: countingKey(checkId) }) > 0

  if ((isError && !data) || (items.isError && !items.data)) {
    return <LoadError message="The stock check did not load." onRetry={() => Promise.all([refetch(), items.refetch()])} />
  }
  if (data === undefined || !items.data) return <p role="status">Loading the stock check…</p>
  if (data === null) return <h2 className="mt-2 text-xl font-bold">This stock check no longer exists</h2>

  const { check, counts } = data
  const isOpen = !check.finishedOn
  const waiting = isOpen ? notCounted(items.data, data) : []
  const { different, same } = splitCounts(counts)
  const item = isOpen ? items.data.find((one) => one.id === itemId) : undefined
  const count = (chosen: string) => {
    setItemId(chosen)
    window.scrollTo({ top: 0 })
  }

  return (
    <>
      <h2 id="check" className="mt-2 text-xl font-bold break-words">
        Stock check: {nameOf(check)}
      </h2>
      <p role="status" className="mt-1 mb-5 text-ink-soft">
        {check.finishedOn ? `Finished ${formatDate(check.finishedOn)}, ${counts.length} counted` : `${counts.length} counted, ${waiting.length} to go`}
      </p>
      {isOpen && (
        <ItemFinder
          organizationId={id}
          items={items.data}
          isHidden={!!item}
          refuse={(found) => whyNotCounted(found, check)}
          onFound={(found) => count(found.id)}
        />
      )}
      {item && (
        <FoundItem key={item.id} organizationId={id} item={item}>
          <CountForm
            organizationId={id}
            checkId={checkId}
            item={item}
            count={counts.find((one) => one.itemId === item.id)}
            onClose={() => setItemId(undefined)}
          />
        </FoundItem>
      )}
      <Counts title="Different from the inventory" counts={different} isOpen isSaving={isSaving} onCount={isOpen ? count : undefined} />
      <Waiting items={waiting} isSaving={isSaving} onCount={count} />
      <Counts title="As expected" counts={same} isSaving={isSaving} onCount={isOpen ? count : undefined} />
      {isOpen && canManageInventory(role) && <Decide organizationId={id} detail={data} waiting={waiting.length} onShort={setShort} />}
      {short.length > 0 && <ShortDialog items={short} onClose={() => setShort([])} />}
    </>
  )
}

interface CountsProps {
  title: string
  counts: StockCount[]
  isOpen?: boolean
  isSaving: boolean
  onCount?: (itemId: string) => void
}

function Counts({ title, counts, isOpen, isSaving, onCount }: CountsProps) {
  if (counts.length === 0) return null
  return (
    <details open={isOpen} className="mt-6">
      <summary className="min-h-11 cursor-pointer content-center font-bold">
        {title} ({counts.length})
      </summary>
      <ul className="divide-y divide-line border-y border-line">
        {counts.map((count) => (
          <li key={count.itemId} className="flex items-center justify-between gap-4 py-2">
            <div className="min-w-0 break-words">
              <p className="font-semibold">{count.itemName}</p>
              <p className={count.isOutdated ? 'font-semibold text-danger' : 'text-ink-soft'}>{describeCount(count)}</p>
              {count.note && <p className="whitespace-pre-line">{count.note}</p>}
            </div>
            {onCount && <CountButton label="Count again" name={count.itemName} isDisabled={isSaving} onClick={() => onCount(count.itemId)} />}
          </li>
        ))}
      </ul>
    </details>
  )
}

function Waiting({ items, isSaving, onCount }: { items: Item[]; isSaving: boolean; onCount: (itemId: string) => void }) {
  if (items.length === 0) return null
  return (
    <details className="mt-6">
      <summary className="min-h-11 cursor-pointer content-center font-bold">Not counted yet ({items.length})</summary>
      <ul className="divide-y divide-line border-y border-line">
        {items.map((item) => (
          <li key={item.id} className="flex items-center justify-between gap-4 py-2">
            <div className="min-w-0 break-words">
              <p className="font-semibold">{item.name}</p>
              <p className="text-ink-soft">{[item.code, describeItem(item)].filter(Boolean).join(' · ')}</p>
            </div>
            <CountButton label="Count" name={item.name} isDisabled={isSaving} onClick={() => onCount(item.id)} />
          </li>
        ))}
      </ul>
    </details>
  )
}

function CountButton({ label, name, isDisabled, onClick }: { label: string; name: string; isDisabled: boolean; onClick: () => void }) {
  return (
    <button
      type="button"
      aria-label={`${label}: ${name}`}
      onClick={onClick}
      disabled={isDisabled}
      className="min-h-11 shrink-0 font-semibold text-cue underline underline-offset-4 disabled:opacity-60"
    >
      {label}
    </button>
  )
}

interface DecideProps {
  organizationId: string
  detail: StockCheckDetail
  waiting: number
  onShort: (items: ShortItem[]) => void
}

function Decide({ organizationId, detail, waiting, onShort }: DecideProps) {
  const [open, setOpen] = useState<'accept' | 'delete'>()
  return (
    <div className="mt-8 flex flex-wrap gap-3 border-t border-line pt-4">
      <Button onClick={() => setOpen('accept')} disabled={detail.counts.length === 0}>
        Accept the result
      </Button>
      <button type="button" onClick={() => setOpen('delete')} className="min-h-11 font-semibold text-danger underline underline-offset-4">
        Delete stock check
      </button>
      {open === 'accept' && <AcceptDialog {...{ organizationId, detail, waiting, onShort }} onClose={() => setOpen(undefined)} />}
      {open === 'delete' && <DeleteDialog {...{ organizationId, detail }} onClose={() => setOpen(undefined)} />}
    </div>
  )
}

function ShortDialog({ items, onClose }: { items: ShortItem[]; onClose: () => void }) {
  return (
    <Dialog title="Accepted, but some are reserved" onClose={onClose}>
      <p className="mt-3">There are not enough left for:</p>
      <ul className="mt-1 list-disc pl-5 break-words">
        {items.flatMap(({ itemName, reservations }) =>
          reservations.map((reservation) => (
            <li key={reservation.id}>
              {itemName}: {describeReservation(reservation)}
            </li>
          )),
        )}
      </ul>
      <p className="mt-3">Tell the people who need them, so they can find something else.</p>
      <div className="mt-6 flex justify-end">
        <Button onClick={onClose}>Close</Button>
      </div>
    </Dialog>
  )
}

interface DialogProps {
  organizationId: string
  detail: StockCheckDetail
  onClose: () => void
}

function AcceptDialog({ organizationId, detail: shown, waiting, onShort, onClose }: DialogProps & Omit<DecideProps, 'detail'>) {
  // As it was when the dialog opened, so that nobody accepts what they have not seen.
  const [{ check, counts }] = useState(shown)
  const changes = counts.flatMap(({ change }) => (change ? [change] : []))
  const outdated = counts.filter(({ isOutdated }) => isOutdated).length
  const none = counts.filter(({ change }) => change?.count === 0)
  const accept = useSave(inventoryKey(organizationId), onClose, async () => {
    const answer = await api.POST('/api/orgs/{organizationId}/inventory/stock-checks/{checkId}/accept', {
      params: { path: { organizationId, checkId: check.id } },
      body: { changes },
    })
    if (answer.data) onShort(answer.data.shortItems)
    return answer
  })
  return (
    <ConfirmDialog
      title="Accept this result?"
      action="Accept"
      isPending={accept.isPending}
      error={accept.error?.message}
      onConfirm={() => accept.mutate()}
      onClose={accept.close}
    >
      <p>
        {changes.length === 0
          ? 'Nothing in the inventory changes.'
          : `The inventory takes over the count and condition of ${changes.length} ${changes.length === 1 ? 'item' : 'items'}.`}{' '}
        The stock check is finished then.
      </p>
      {none.length > 0 && <p className="mt-2">None are left of {none.map(({ itemName }) => itemName).join(', ')}, so {none.length === 1 ? 'it is' : 'they are'} retired.</p>}
      {waiting > 0 && <p className="mt-2 font-semibold">{waiting} not counted yet. {waiting === 1 ? 'It stays as it is.' : 'They stay as they are.'}</p>}
      {outdated > 0 && <p className="mt-2 font-semibold">{outdated} changed since {outdated === 1 ? 'it was' : 'they were'} counted and will be left out.</p>}
    </ConfirmDialog>
  )
}

function DeleteDialog({ organizationId, detail: { check }, onClose }: DialogProps) {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const key = stockChecksKey(organizationId)
  const remove = useSave(key, () => void navigate(`/orgs/${organizationId}/inventory/stock-checks`), async () => {
    const answer = await api.DELETE('/api/orgs/{organizationId}/inventory/stock-checks/{checkId}', {
      params: { path: { organizationId, checkId: check.id } },
    })
    if (answer.response.ok) queryClient.setQueryData([...key, check.id], null)
    return answer
  })
  return (
    <ConfirmDialog
      title="Delete this stock check?"
      action="Delete"
      isDanger
      isPending={remove.isPending}
      error={remove.error?.message}
      onConfirm={() => remove.mutate()}
      onClose={() => {
        if (!remove.isPending) onClose()
      }}
    >
      <p>Everything counted in it is deleted. The inventory stays as it is.</p>
    </ConfirmDialog>
  )
}
