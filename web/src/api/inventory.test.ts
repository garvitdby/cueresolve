import { expect, test } from 'vitest'
import { describeItem, filterItems, placesOf, type Item } from './inventory'
import { fit, middle } from './shrinkPhoto'

const item = (name: string, more: Partial<Item> = {}): Item => ({
  id: name, code: 'B4KX', name, category: 'Prop', count: 1, size: null, condition: 'Good', place: null, note: null, isRetired: false, out: 0, photoId: null, ...more,
})
const all = { search: '', category: '', place: '', isRetired: false }

test('items are found by any of their words, in Hindi too', () => {
  const items = [
    item('Brass lamp', { code: 'H7RT', place: 'Green trunk', note: 'From Asha' }),
    item('पीतल का दीया', { category: 'Set', place: 'green trunk' }),
    item('Old lamp', { isRetired: true }),
  ]
  const names = (filter: Partial<typeof all>) => filterItems(items, { ...all, ...filter }).map(({ name }) => name)
  expect(names({})).toEqual(['Brass lamp', 'पीतल का दीया'])
  expect(names({ search: ' LAMP trunk' })).toEqual(['Brass lamp'])
  expect(names({ search: 'h7rt' })).toEqual(['Brass lamp'])
  expect(names({ search: 'दीया' })).toEqual(['पीतल का दीया'])
  // One letter that Unicode can write in two ways, as in कपड़े.
  const notes = ['\u095c', '\u0921\u093c'].map((letter) => item(letter, { note: `कप${letter}े` }))
  for (const { note } of notes) expect(filterItems(notes, { ...all, search: note! })).toHaveLength(2)
  expect(names({ place: 'Green trunk' })).toHaveLength(2)
  expect(names({ category: 'Set' })).toEqual(['पीतल का दीया'])
  expect(names({ isRetired: true })).toEqual(['Old lamp'])
  expect(placesOf(items)).toEqual(['Green trunk'])
})

test('one piece needs no count', () => {
  expect(describeItem(item('Chair', { count: 12, size: 'Large', place: 'Store' }))).toBe('12 pieces · Size: Large · Kept in: Store')
  expect(describeItem(item('Crown'))).toBe('')
})

test('photos get smaller, never larger', () => {
  expect(fit(4000, 3000, 1200)).toEqual({ width: 1200, height: 900 })
  expect(fit(300, 200, 1200)).toEqual({ width: 300, height: 200 })
  expect(fit(10000, 1, 1200)).toEqual({ width: 1200, height: 1 })
  expect(middle(400, 300)).toEqual({ x: 50, y: 0, side: 300 })
})
