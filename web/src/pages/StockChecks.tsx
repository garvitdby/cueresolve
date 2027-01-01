import { useState } from 'react'
import { Link, useNavigate, useOutletContext } from 'react-router'
import { api } from '../api/client'
import { placesOf, useItems } from '../api/inventory'
import { canLendItems } from '../api/lending'
import { formatDate } from '../api/productions'
import { nameOf, stockChecksKey, useStockChecks, type StockCheck } from '../api/stockChecks'
import { Button } from '../components/Button'
import { LoadError } from '../components/LoadError'
import { useSave } from '../components/useSave'
import type { CurrentOrganization } from './Organization'

export function StockChecks() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  return (
    <section aria-labelledby="checks">
      <Link to={`/orgs/${id}/inventory`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
        Back to the inventory
      </Link>
      <h2 id="checks" className="mt-2 text-xl font-bold">
        Stock check
      </h2>
      {canLendItems(role) ? <Checks organizationId={id} /> : <p className="mt-3">Only crew and managers can do a stock check.</p>}
    </section>
  )
}

function Checks({ organizationId }: { organizationId: string }) {
  const { data, isError, refetch } = useStockChecks(organizationId)
  if (isError && !data) return <LoadError message="The stock checks did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading the stock checks…</p>
  return (
    <>
      <Start organizationId={organizationId} />
      <List title="Going on now" checks={data.filter((check) => !check.finishedOn)} />
      <List title="Finished" checks={data.filter((check) => check.finishedOn)} />
    </>
  )
}

function List({ title, checks }: { title: string; checks: StockCheck[] }) {
  if (checks.length === 0) return null
  return (
    <>
      <h3 className="mt-8 font-bold">{title}</h3>
      <ul className="mt-1 divide-y divide-line border-y border-line">
        {checks.map((check) => (
          <li key={check.id} className="py-2 break-words">
            <Link to={check.id} className="inline-flex min-h-11 items-center font-semibold text-cue underline underline-offset-4">
              {nameOf(check)}
            </Link>
            <p className="text-ink-soft">
              {check.finishedOn ? `Finished ${formatDate(check.finishedOn)}` : `Started ${formatDate(check.startedOn)}`}, {check.counted} counted
            </p>
          </li>
        ))}
      </ul>
    </>
  )
}

function Start({ organizationId }: { organizationId: string }) {
  const items = useItems(organizationId)
  const [place, setPlace] = useState('')
  // Chosen here, so trying again after a lost answer does not start two.
  const [checkId, setCheckId] = useState(() => crypto.randomUUID())
  const navigate = useNavigate()
  const start = useSave(stockChecksKey(organizationId), () => void navigate(checkId), () =>
    api.POST('/api/orgs/{organizationId}/inventory/stock-checks', {
      params: { path: { organizationId } },
      body: { id: checkId, place: place || null },
    }),
  )
  return (
    <form
      className="mt-3 max-w-prose"
      onSubmit={(event) => {
        event.preventDefault()
        start.mutate()
      }}
    >
      <p>
        Count what is really there, alone or with several phones at once. You can stop and go on later. Nothing in the inventory changes until
        a manager accepts the result.
      </p>
      <div className="mt-4 flex flex-wrap items-end gap-3">
        <label className="min-w-0 flex-1 basis-52 font-semibold">
          What to check
          <select
            value={place}
            onChange={(event) => {
              setPlace(event.target.value)
              setCheckId(crypto.randomUUID())
            }}
            disabled={start.isPending}
            className="field mt-1 w-full font-normal"
          >
            <option value="">Everything</option>
            {placesOf((items.data ?? []).filter((item) => !item.isRetired)).map((option) => (
              <option key={option} value={option}>
                Kept in: {option}
              </option>
            ))}
          </select>
        </label>
        <Button type="submit" disabled={start.isPending}>
          Start
        </Button>
      </div>
      {start.isError && (
        <p role="alert" className="mt-3 font-semibold text-danger">
          {start.error.message}
        </p>
      )}
    </form>
  )
}
