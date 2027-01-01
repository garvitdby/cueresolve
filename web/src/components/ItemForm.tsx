import { useState } from 'react'
import { api } from '../api/client'
import { categoryNames, conditionNames, inventoryKey, type Item, type ItemCategory, type ItemCondition, type ItemDetails } from '../api/inventory'
import { SavingForm } from './SavingForm'
import { useSave } from './useSave'

interface Props {
  organizationId: string
  /** Left out when adding one. */
  item?: Item
  places: string[]
  onClose: () => void
}

export function ItemForm({ organizationId, item, places, onClose }: Props) {
  // As it was when the form opened. The server refuses to replace what someone else changed since.
  const [from] = useState<ItemDetails>(
    item ?? { name: '', category: 'Prop', count: 1, size: null, condition: 'Good', place: null, note: null },
  )
  const [to, setTo] = useState(from)
  const change = (changes: Partial<ItemDetails>) => setTo((now) => ({ ...now, ...changes }))

  const save = useSave(inventoryKey(organizationId), onClose, () =>
    item
      ? api.PUT('/api/orgs/{organizationId}/inventory/{itemId}', {
          params: { path: { organizationId, itemId: item.id } },
          body: { from: details(from), to: details(to) },
        })
      : api.POST('/api/orgs/{organizationId}/inventory', { params: { path: { organizationId } }, body: details(to) }),
  )

  return (
    <SavingForm title={item ? 'Edit item' : 'Add item'} save={save}>
      <label className="font-semibold">
        Name
        <input
          value={to.name}
          onChange={(event) => change({ name: event.target.value })}
          required
          maxLength={120}
          autoComplete="off"
          placeholder="Brass lamp"
          className="field mt-1 w-full font-normal"
        />
      </label>
      <div className="grid grid-cols-2 gap-4">
        <label className="min-w-0 font-semibold">
          Category
          <select
            value={to.category}
            onChange={(event) => change({ category: event.target.value as ItemCategory })}
            className="field mt-1 w-full font-normal"
          >
            {Object.entries(categoryNames).map(([value, name]) => (
              <option key={value} value={value}>
                {name}
              </option>
            ))}
          </select>
        </label>
        <label className="min-w-0 font-semibold">
          How many
          <input
            type="number"
            inputMode="numeric"
            min={1}
            max={9999}
            required
            value={to.count || ''}
            onChange={(event) => change({ count: Number(event.target.value) })}
            className="field mt-1 w-full font-normal tabular-nums"
          />
        </label>
        <label className="min-w-0 font-semibold">
          Size (optional)
          <input
            value={to.size ?? ''}
            onChange={(event) => change({ size: event.target.value })}
            maxLength={60}
            autoComplete="off"
            className="field mt-1 w-full font-normal"
          />
        </label>
        <label className="min-w-0 font-semibold">
          Condition
          <select
            value={to.condition}
            onChange={(event) => change({ condition: event.target.value as ItemCondition })}
            className="field mt-1 w-full font-normal"
          >
            {Object.entries(conditionNames).map(([value, name]) => (
              <option key={value} value={value}>
                {name}
              </option>
            ))}
          </select>
        </label>
      </div>
      <label className="font-semibold">
        Kept in (optional)
        <input
          value={to.place ?? ''}
          onChange={(event) => change({ place: event.target.value })}
          maxLength={100}
          autoComplete="off"
          list="places"
          placeholder="Green trunk, store room"
          className="field mt-1 w-full font-normal"
        />
        <datalist id="places">
          {places.map((place) => (
            <option key={place} value={place} />
          ))}
        </datalist>
      </label>
      <div>
        <label className="font-semibold">
          Note (optional)
          <textarea
            value={to.note ?? ''}
            onChange={(event) => change({ note: event.target.value })}
            maxLength={2000}
            rows={3}
            className="field mt-1 w-full py-2 font-normal"
          />
        </label>
        <p className="text-ink-soft">Everyone in your organization can read this.</p>
      </div>
    </SavingForm>
  )
}

/** Without the other fields of an item. */
const details = ({ name, category, count, size, condition, place, note }: ItemDetails): ItemDetails => ({
  name, category, count, size, condition, place, note,
})
