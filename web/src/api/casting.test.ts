import { expect, test } from 'vitest'
import { changedNames, changedParts, clashText, peopleNames, sceneName, type CastPerson } from './casting'

const ravi: CastPerson = { name: 'Ravi', part: 'Main', isYou: true, contactId: 'r' }
const asha: CastPerson = { name: 'Asha', part: 'Understudy', isYou: false, contactId: 'a' }

test('scenes are named with their act', () => {
  expect(sceneName({ act: 'ACT I', title: 'Scene 2' })).toBe('ACT I, Scene 2')
  expect(sceneName({ act: null, title: 'दृश्य १' })).toBe('दृश्य १')
  expect(sceneName({ act: null, title: null })).toBe('Before the first heading')
})

test('people are listed with what is special about them', () => {
  expect(peopleNames([ravi, asha, { ...asha, isYou: true }])).toBe('Ravi (you), Asha (understudy), Asha (you, understudy)')
  expect(clashText({ person: 'Ravi', characters: ['Ram', 'Guard'] })).toBe('Ravi plays Ram and Guard in this scene.')
})

test('only changes are sent', () => {
  expect(changedNames(['A', 'B'], ['B', 'C'])).toEqual({ added: ['C'], removed: ['A'] })
  expect(changedParts([ravi, asha], { r: 'Main', a: null, m: 'Understudy', x: null })).toEqual([
    { contactId: 'a', part: null },
    { contactId: 'm', part: 'Understudy' },
  ])
})
