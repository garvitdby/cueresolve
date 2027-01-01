import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { api } from '../api/client'
import { conditionNames, inventoryKey, type Item, type ItemCondition } from '../api/inventory'
import { failure } from '../api/organizations'
import { countingKey, stockChecksKey, withCount, type StockCheckDetail, type StockCount } from '../api/stockChecks'
import { Button } from './Button'

interface Props {
  organizationId: string
  checkId: string
  item: Item
  /** What was counted before, if anything. */
  count?: StockCount
  onClose: () => void
}

export function CountForm({ organizationId, checkId, item: itemNow, count: countNow, onClose }: Props) {
  // As the person saw it while counting. What changes meanwhile is only shown after the server refused because of it.
  const [{ item, count }, setShown] = useState({ item: itemNow, count: countNow })
  const expected = item.count - item.out
  // One piece is there once its label was scanned. More have to be counted, so the field does not suggest a number.
  const [found, setFound] = useState(count ? count.found : expected === 1 ? 1 : NaN)
  // Left alone, it follows the item, so that it cannot undo what a manager entered.
  const [chosen, setChosen] = useState<ItemCondition>()
  const condition = chosen ?? count?.change?.condition ?? item.condition
  const [note, setNote] = useState(count?.note ?? '')
  const queryClient = useQueryClient()
  const key = [...stockChecksKey(organizationId), checkId]

  const showLatest = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: key }),
      queryClient.invalidateQueries({ queryKey: inventoryKey(organizationId), exact: true }),
    ])
    const items = queryClient.getQueryData<Item[]>(inventoryKey(organizationId))
    const detail = queryClient.getQueryData<StockCheckDetail | null>(key)
    setShown({
      item: items?.find(({ id }) => id === item.id) ?? item,
      count: detail ? detail.counts.find(({ itemId }) => itemId === item.id) : count,
    })
  }

  const save = useMutation({
    mutationKey: countingKey(checkId),
    mutationFn: async () => {
      const { data, error, response } = await api.PUT('/api/orgs/{organizationId}/inventory/stock-checks/{checkId}/items/{itemId}', {
        params: { path: { organizationId, checkId, itemId: item.id } },
        body: {
          found,
          condition,
          note,
          item: { count: item.count, out: item.out, condition: item.condition },
          before: count ? { found: count.found, condition: count.condition, note: count.note } : null,
        },
      })
      if (response.status === 404 || response.status === 409) await showLatest()
      if (!data) throw failure(error, 'This was not saved. Please try again.')
      return data
    },
    onSuccess: async (saved) => {
      // A reload that is under way may not know of this count yet.
      await queryClient.cancelQueries({ queryKey: key })
      // Only this line, because loading everything again after each item would cost a phone a lot of data.
      queryClient.setQueryData<StockCheckDetail | null>(key, (detail) => detail && withCount(detail, saved))
      onClose()
    },
  })

  return (
    <form
      className="mt-4 max-w-sm"
      onSubmit={(event) => {
        event.preventDefault()
        save.mutate()
      }}
    >
      <fieldset disabled={save.isPending} className="grid gap-4">
        <p>
          {expected} {expected === 1 ? 'is' : 'are'} expected here{item.out > 0 && `, ${item.out} ${item.out === 1 ? 'is' : 'are'} lent`}.
          {count && ` Counted before: ${count.found}.`}
        </p>
        <label className="font-semibold">
          How many are here
          <input
            type="number"
            inputMode="numeric"
            min={0}
            max={9999}
            required
            value={Number.isNaN(found) ? '' : found}
            onChange={(event) => setFound(event.target.valueAsNumber)}
            className="field mt-1 w-full font-normal tabular-nums"
          />
        </label>
        <label className="font-semibold">
          Condition
          <select value={condition} onChange={(event) => setChosen(event.target.value as ItemCondition)} className="field mt-1 w-full font-normal">
            {Object.entries(conditionNames).map(([value, name]) => (
              <option key={value} value={value}>
                {name}
              </option>
            ))}
          </select>
        </label>
        <label className="font-semibold">
          Note (optional)
          <textarea
            value={note}
            onChange={(event) => setNote(event.target.value)}
            maxLength={500}
            rows={2}
            className="field mt-1 w-full py-2 font-normal"
          />
        </label>
        {save.isError && (
          <p role="alert" className="font-semibold break-words text-danger">
            {save.error.message}
          </p>
        )}
        <div className="flex flex-wrap gap-3">
          <Button type="submit">
            Save and go on
          </Button>
          <Button look="secondary" onClick={onClose}>
            Skip
          </Button>
        </div>
      </fieldset>
    </form>
  )
}
