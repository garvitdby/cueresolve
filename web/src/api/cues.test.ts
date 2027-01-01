import { expect, test } from 'vitest'
import { describePlace, hasWord, inShowOrder, suggestNumber, type Cue } from './cues'

const lines = ['a', 'b', 'c'].map((id) => ({ id, text: 'My heart: the castle of art' }))
const cue = (lineId: string, number: number, details: Partial<Cue> = {}): Cue => ({
  id: `${lineId}${number}`,
  lineId,
  type: 'Light',
  number,
  place: 'Before',
  word: null,
  standbyNote: null,
  goNote: null,
  lostLine: null,
  ...details,
})

test('cues come in the order they are called', () => {
  const cues = [
    cue('c', 1),
    cue('a', 5, { place: 'After' }),
    cue('a', 9, { word: 'castle', place: 'After' }),
    cue('a', 7),
    cue('a', 6.5),
    cue('gone', 2),
  ]
  expect(inShowOrder(cues, lines).map(({ number }) => number)).toEqual([6.5, 7, 9, 5, 1])
  expect(cues.map(describePlace).slice(0, 3)).toEqual(['Before the line', 'After the line', 'On “castle”'])
})

test('cues on words come in the order of the line', () => {
  const [art, castle] = [cue('a', 1, { word: 'Art' }), cue('a', 5, { word: 'castle' })]
  expect(inShowOrder([art, castle], lines).map(({ word }) => word)).toEqual(['castle', 'Art'])
  expect(suggestNumber([castle], lines, { type: 'Light', lineId: 'a', place: 'Before', word: 'my' })).toBe(1)
  expect(suggestNumber([castle], lines, { type: 'Light', lineId: 'a', place: 'Before', word: 'art' })).toBe(6)
})

test('a word to go on is found in its line', () => {
  expect(hasWord('Open the Castle gate', ' castle ')).toBe(true)
  expect(hasWord('Open the palace gate', 'castle')).toBe(false)
  expect(hasWord('बेटा, आओ।', 'आओ')).toBe(true)
})

test('the next number fits between its neighbours', () => {
  const at = (lineId: string, cues: Cue[]) => suggestNumber(inShowOrder(cues, lines), lines, { type: 'Light', lineId, place: 'Before', word: null })
  expect(at('a', [])).toBe(1)
  expect(at('b', [cue('a', 12.5)])).toBe(13)
  expect(at('b', [cue('a', 1), cue('c', 10)])).toBe(2)
  expect(at('b', [cue('a', 12), cue('c', 13)])).toBe(12.5)
  expect(at('b', [cue('a', 12.5), cue('c', 13)])).toBe(12.6)
  expect(at('b', [cue('a', 12.9), cue('c', 13)])).toBe(12.91)
  expect(at('a', [cue('b', 1)])).toBe(0.5)
  // Another type has numbers of its own.
  expect(at('b', [cue('a', 4, { type: 'Sound' })])).toBe(1)
  // Out of order, or no room left.
  expect(at('b', [cue('a', 20), cue('c', 3)])).toBe(21)
  expect(at('b', [cue('a', 1), cue('c', 1.01)])).toBe(2)
})
