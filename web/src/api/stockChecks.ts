import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import { conditionNames, inventoryKey, type Item } from './inventory'
import type { components } from './schema'

export type StockCheck = components['schemas']['StockCheckResponse']
export type StockCheckDetail = components['schemas']['StockCheckDetailResponse']
export type ShortItem = components['schemas']['ShortItemResponse']
export type StockCount = components['schemas']['StockCountResponse']

export const stockChecksKey = (organizationId: string) => [...inventoryKey(organizationId), 'stock-checks']

export function useStockChecks(organizationId: string) {
  return useQuery({
    queryKey: stockChecksKey(organizationId),
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/inventory/stock-checks', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load the stock checks')
      return data
    },
  })
}

export const countingKey = (checkId: string) => ['count-item', checkId]

/** Null when it does not exist, or no longer does. */
export function useStockCheck(organizationId: string, checkId: string) {
  return useQuery({
    queryKey: [...stockChecksKey(organizationId), checkId],
    queryFn: async () => {
      const { data, response } = await api.GET('/api/orgs/{organizationId}/inventory/stock-checks/{checkId}', {
        params: { path: { organizationId, checkId } },
      })
      if (response.status === 404) return null
      if (!data) throw new Error('Could not load the stock check')
      return data
    },
  })
}

export const nameOf = ({ place }: Pick<StockCheck, 'place'>) => place ?? 'Everything'

const isIn = (item: Item, { place }: Pick<StockCheck, 'place'>) => !place || item.place?.toLowerCase() === place.toLowerCase()

/** Why an item does not belong in this stock check, or undefined. */
export function whyNotCounted(item: Item, check: Pick<StockCheck, 'place'>) {
  if (item.isRetired) return `${item.name} is retired, so it is not counted.`
  if (!isIn(item, check)) return `${item.name} is kept in: ${item.place ?? 'no place recorded'}. It is not part of this stock check.`
}

/** What has not been counted yet. Items that are all lent have nothing to count. */
export function notCounted(items: Item[], { check, counts }: StockCheckDetail) {
  const counted = new Set(counts.map(({ itemId }) => itemId))
  return items.filter((item) => !counted.has(item.id) && !whyNotCounted(item, check) && item.count > item.out)
}

/** Those with something to decide first, in the order they come. */
export function splitCounts(counts: StockCount[]) {
  const isDifferent = (count: StockCount) => count.isOutdated || count.change !== null || count.found !== count.expected
  return { different: counts.filter(isDifferent), same: counts.filter((count) => !isDifferent(count)) }
}

/** Such as "2 missing: 5 found, 7 expected". */
export function describeCount({ found, expected, condition, isOutdated, change }: StockCount) {
  if (isOutdated) return 'Changed since it was counted. Please count it again.'
  const difference = found - expected
  const counts = `${found} found, ${expected} expected`
  const result = difference === 0 ? `${found} found` : difference < 0 ? `${-difference} missing: ${counts}` : `${difference} too many: ${counts}`
  return change || condition !== 'Good' ? `${result}. Condition: ${conditionNames[condition].toLowerCase()}` : result
}

/** The list with one count added or replaced, in the order of the names. */
export const withCount = (detail: StockCheckDetail, count: StockCount): StockCheckDetail => {
  const counts = [...detail.counts.filter(({ itemId }) => itemId !== count.itemId), count].sort((a, b) => a.itemName.localeCompare(b.itemName))
  return { check: { ...detail.check, counted: counts.length }, counts }
}
