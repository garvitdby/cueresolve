import { lazy, Suspense, useState } from 'react'
import { Link, useOutletContext, useSearchParams } from 'react-router'
import { categoryNames, filterItems, placesOf, useItems } from '../api/inventory'
import { labelSizes, toSheets, type LabelSize } from '../api/labels'
import { Button } from '../components/Button'
import { Choice } from '../components/Choice'
import { Filter } from '../components/Filter'
import { LoadError } from '../components/LoadError'
import type { CurrentOrganization } from './Organization'

const LabelSheets = lazy(() => import('../components/LabelSheets').then((file) => ({ default: file.LabelSheets })))

export function Labels() {
  const { id } = useOutletContext<CurrentOrganization>()
  const { data, isError, refetch } = useItems(id)
  const [search] = useSearchParams()
  const [filter, setFilter] = useState({ search: '', category: '', place: '', isRetired: false })
  // From an item's own page, that one is chosen already.
  const [chosen, setChosen] = useState(() => new Set(search.getAll('item')))
  const [size, setSize] = useState<LabelSize>('large')
  const [hasLines, setHasLines] = useState(true)

  if (isError && !data) return <LoadError message="The inventory did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading the inventory…</p>

  const shown = filterItems(data, filter)
  const items = data.filter((item) => chosen.has(item.id) && !item.isRetired)
  const sheets = toSheets(items, size).length
  const choose = (ids: string[], isChosen: boolean) =>
    setChosen((now) => {
      const next = new Set(now)
      for (const itemId of ids) if (isChosen) next.add(itemId)
        else next.delete(itemId)
      return next
    })

  return (
    <section aria-labelledby="labels">
      <div className="print:hidden">
        <Link to={`/orgs/${id}/inventory`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
          Back to the inventory
        </Link>
        <h2 id="labels" className="mt-2 text-xl font-bold">
          Print labels
        </h2>
        <p className="mt-1 max-w-prose">
          Choose items, print the sheet and stick a label on each. Several identical things share one label, for example on their box. Scanning
          it with a phone’s camera opens the item.
        </p>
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
            options={placesOf(data).map((place) => [place, place] as const)}
          />
        </div>
        <div className="mt-4 flex flex-wrap gap-3">
          <Button look="secondary" onClick={() => choose(shown.map((item) => item.id), true)} disabled={shown.length === 0}>
            Choose all {shown.length} shown
          </Button>
          <Button look="secondary" onClick={() => setChosen(new Set())} disabled={chosen.size === 0}>
            Choose none
          </Button>
        </div>
        <ul className="mt-3 max-h-80 divide-y divide-line overflow-y-auto border-y border-line">
          {shown.map((item) => (
            <li key={item.id}>
              <Choice
                type="checkbox"
                label={`${item.name} (${item.code})`}
                checked={chosen.has(item.id)}
                onChange={(isChosen) => choose([item.id], isChosen)}
              />
            </li>
          ))}
        </ul>
        <fieldset className="mt-5">
          <legend className="font-semibold">Size</legend>
          {(Object.keys(labelSizes) as LabelSize[]).map((option) => (
            <Choice
              key={option}
              type="radio"
              name="size"
              label={labelSizes[option].name}
              checked={size === option}
              onChange={() => setSize(option)}
            />
          ))}
          <p className="text-ink-soft">Large ones can be read from further away and in poor light.</p>
        </fieldset>
        <Choice type="checkbox" label="Lines for cutting, on plain paper" checked={hasLines} onChange={setHasLines} />
        <p role="status" className="mt-3 font-semibold">
          {items.length === 0
            ? 'Nothing is chosen yet.'
            : `${items.length} ${items.length === 1 ? 'label' : 'labels'} on ${sheets} ${sheets === 1 ? 'sheet' : 'sheets'}`}
        </p>
        <Button onClick={() => window.print()} disabled={items.length === 0} className="mt-3">
          Print or save as PDF
        </Button>
        <p className="mt-2 max-w-prose text-ink-soft">In the print window, choose A4 and a scale of 100%, or the labels will not fit sticker sheets.</p>
      </div>
      <div className="mt-6 overflow-x-auto print:mt-0 print:overflow-visible">
        <Suspense fallback={<p role="status">Preparing the labels…</p>}>
          {items.length > 0 && <LabelSheets organizationId={id} items={items} size={size} hasLines={hasLines} />}
        </Suspense>
      </div>
    </section>
  )
}
