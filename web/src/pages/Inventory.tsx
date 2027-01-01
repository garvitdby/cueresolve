import { useState } from 'react'
import { Link, useOutletContext } from 'react-router'
import { canManageInventory, categoryNames, conditionNames, describeItem, filterItems, photoUrl, placesOf, useItems } from '../api/inventory'
import { canLendItems } from '../api/lending'
import { Button } from '../components/Button'
import { Choice } from '../components/Choice'
import { Filter } from '../components/Filter'
import { ItemForm } from '../components/ItemForm'
import { LoadError } from '../components/LoadError'
import type { CurrentOrganization } from './Organization'

export function Inventory() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  const { data, isError, refetch } = useItems(id)
  const [filter, setFilter] = useState({ search: '', category: '', place: '', isRetired: false })
  const [isAdding, setIsAdding] = useState(false)
  const canEdit = canManageInventory(role)

  if (isError && !data) return <LoadError message="The inventory did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading the inventory…</p>

  const shown = filterItems(data, filter)
  const total = data.filter(({ isRetired }) => isRetired === filter.isRetired).length
  const places = placesOf(data)
  return (
    <section aria-labelledby="inventory">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 id="inventory" className="text-xl font-bold">
          Inventory
        </h2>
        {canEdit && (
          <div className="flex flex-wrap gap-3">
            <Link to="import" className="inline-flex min-h-11 items-center rounded border border-ink-soft bg-sheet px-4 font-semibold">
              Import CSV
            </Link>
            <Button onClick={() => setIsAdding(true)}>Add item</Button>
          </div>
        )}
      </div>
      {data.length > 0 && canLendItems(role) && (
        <div className="mt-2 flex flex-wrap gap-x-6">
          {[
            ['scan', 'Scan a label'],
            ['out', 'See what is out'],
            ['stock-checks', 'Stock check'],
            ['labels', 'Print labels'],
          ].map(([to, label]) => (
            <Link key={to} to={to} className="inline-flex min-h-11 items-center font-semibold text-cue underline underline-offset-4">
              {label}
            </Link>
          ))}
        </div>
      )}
      {data.length === 0 ? (
        <p className="mt-3 max-w-prose">
          {canEdit
            ? 'Nothing here yet. Add props, costumes, set pieces and equipment one by one, or import the list you already have.'
            : 'Nothing here yet.'}
        </p>
      ) : (
        <>
          <input
            type="search"
            aria-label="Search the inventory"
            placeholder="Search name, code, place or note"
            value={filter.search}
            onChange={(event) => setFilter({ ...filter, search: event.target.value })}
            className="field mt-5 w-full"
          />
          <div className="mt-3 grid grid-cols-2 gap-3 sm:max-w-lg">
            <Filter
              label="Category"
              value={filter.category}
              onChange={(category) => setFilter({ ...filter, category })}
              options={Object.entries(categoryNames)}
            />
            <Filter
              label="Kept in"
              value={filter.place}
              onChange={(place) => setFilter({ ...filter, place })}
              options={places.map((place) => [place, place] as const)}
            />
          </div>
          {(filter.isRetired || data.some(({ isRetired }) => isRetired)) && (
            <Choice
              type="checkbox"
              label="Show retired items instead"
              checked={filter.isRetired}
              onChange={(isRetired) => setFilter({ ...filter, isRetired })}
            />
          )}
          <p role="status" className="mt-3 text-ink-soft">
            {shown.length === total ? `${total} in total` : `${shown.length} of ${total}`}
          </p>
          <ul className="mt-2 divide-y divide-line border-y border-line">
            {shown.map((item) => (
              <li key={item.id}>
                <Link to={item.id} className="flex min-h-11 items-start gap-4 py-3">
                  {item.photoId ? (
                    <img
                      src={photoUrl(id, item.photoId, 'thumbnail')}
                      alt=""
                      loading="lazy"
                      width={64}
                      height={64}
                      className="size-16 shrink-0 rounded border border-line object-cover"
                    />
                  ) : (
                    <span aria-hidden="true" className="size-16 shrink-0 rounded border border-dashed border-line" />
                  )}
                  <span className="min-w-0 flex-1 break-words">
                    <span className="font-semibold text-cue underline underline-offset-4">{item.name}</span>
                    <span className="block text-ink-soft">
                      {[categoryNames[item.category], describeItem(item)].filter(Boolean).join(' · ')}
                    </span>
                    {item.out > 0 && <span className="block">{item.out === item.count ? 'Out' : `${item.out} of ${item.count} out`}</span>}
                    {item.condition !== 'Good' && <span className="block font-semibold">{conditionNames[item.condition]}</span>}
                  </span>
                  <span className="shrink-0 tabular-nums text-ink-soft">{item.code}</span>
                </Link>
              </li>
            ))}
          </ul>
        </>
      )}
      {isAdding && <ItemForm organizationId={id} places={places} onClose={() => setIsAdding(false)} />}
    </section>
  )
}
