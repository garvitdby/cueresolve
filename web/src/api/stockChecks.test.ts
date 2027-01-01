import { expect, test } from 'vitest'
import type { Item } from './inventory'
import { describeCount, notCounted, splitCounts, whyNotCounted, withCount, type StockCheckDetail, type StockCount } from './stockChecks'

const item = (name: string, more: Partial<Item> = {}): Item => ({
  id: name, code: 'B4KX', name, category: 'Prop', count: 1, size: null, condition: 'Good', place: 'Trunk', note: null, isRetired: false, out: 0, photoId: null, ...more,
})
const count = (itemName: string, more: Partial<StockCount> = {}): StockCount => ({
  itemId: itemName, itemName, expected: 7, found: 7, condition: 'Good', note: null, isOutdated: false, change: null, ...more,
})
const check = { id: '1', place: 'trunk', startedOn: '2027-01-02', finishedOn: null, counted: 1 }

test('what is lent, retired, elsewhere or counted is not waiting to be counted', () => {
  const items = [item('Lamp'), item('Crown', { out: 1 }), item('Sword', { isRetired: true }), item('Chair', { place: 'Store' }), item('Cup'), item('Box', { place: null })]
  const detail: StockCheckDetail = { check, counts: [count('Cup')] }
  expect(notCounted(items, detail).map(({ name }) => name)).toEqual(['Lamp'])
  expect(notCounted(items, { ...detail, check: { ...check, place: null } }).map(({ name }) => name)).toEqual(['Lamp', 'Chair', 'Box'])
  expect(whyNotCounted(items[3], check)).toContain('kept in: Store')
  expect(whyNotCounted(items[0], check)).toBeUndefined()
})

test('counts say what is missing, too many or to be done again', () => {
  const change = { itemId: 'Lamp', count: 5, condition: 'Worn' as const }
  expect(describeCount(count('Lamp'))).toBe('7 found')
  expect(describeCount(count('Lamp', { found: 5, condition: 'Worn', change }))).toBe('2 missing: 5 found, 7 expected. Condition: worn')
  expect(describeCount(count('Lamp', { found: 8 }))).toBe('1 too many: 8 found, 7 expected')
  expect(describeCount(count('Lamp', { isOutdated: true }))).toContain('count it again')
  const { different, same } = splitCounts([count('A'), count('B', { found: 1 }), count('C', { isOutdated: true }), count('D', { change })])
  expect([different.length, same.length]).toEqual([3, 1])
})

test('a new count takes its place among the others', () => {
  const detail = withCount(withCount({ check, counts: [count('Cup')] }, count('Axe')), count('Cup', { found: 3 }))
  expect(detail.counts.map(({ itemName, found }) => [itemName, found])).toEqual([['Axe', 7], ['Cup', 3]])
  expect(detail.check.counted).toBe(2)
})
