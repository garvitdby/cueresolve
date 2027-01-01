import { expect, test } from 'vitest'
import type { Casting } from './casting'
import { callsFor, changedTimes, chosenBefore, clockAt, followScenes, inScriptOrder, isPossible, lengthOf, offsetAt, ownCallTime, type ChosenScene } from './sceneCalls'

const person = (name: string, part: 'Main' | 'Understudy' = 'Main') => ({ contactId: name.toLowerCase(), name, part, isYou: false })
const scene = (id: string | null, speaking: string[], silent: string[] = []) => ({ id, act: null, title: id, speaking, silent, clashes: [] })
const casting: Casting = {
  hasScript: true,
  characters: [
    { id: '1', name: 'Hamlet', lines: 9, people: [person('Ravi'), person('Asha', 'Understudy')] },
    { id: '2', name: 'राजा', lines: 5, people: [person('Meera')] },
    { id: '3', name: 'Guard', lines: 0, people: [person('Ravi')] },
    { id: null, name: 'Ghost', lines: 2, people: [] },
  ],
  scenes: [scene(null, ['राजा']), scene('one', ['Hamlet', 'Ghost']), scene('two', ['राजा'], ['Guard']), scene('three', ['Hamlet'])],
}
const chosen = (lineId: string | null, offset: number | null = null): ChosenScene => ({ id: null, lineId, name: `Scene ${lineId}`, offset })

test('scenes call exactly the people who are in them, for their first one', () => {
  const { calls, uncast } = callsFor([chosen('one', 60), chosen('two', 30), chosen('three', 90)], casting, false)
  expect(calls).toEqual([
    { contactId: 'ravi', name: 'Ravi', offset: 30, reasons: ['Hamlet in Scene one', 'Guard in Scene two', 'Hamlet in Scene three'] },
    { contactId: 'meera', name: 'Meera', offset: 30, reasons: ['राजा in Scene two'] },
  ])
  expect(uncast).toEqual(['Ghost'])
  // A scene without a time starts with the event.
  expect(callsFor([chosen('one', 60), chosen('three')], casting, false).calls[0].offset).toBeNull()
  // What the script has lost says nothing, and neither does what comes before the first heading.
  expect(callsFor([chosen(null)], casting, true)).toEqual({ calls: [], uncast: [] })
})

test('understudies come only when asked for', () => {
  expect(callsFor([chosen('three')], casting, true).calls.map(({ name, reasons }) => [name, reasons[0]])).toEqual([
    ['Ravi', 'Hamlet in Scene three'],
    ['Asha', 'Hamlet (understudy) in Scene three'],
  ])
})

test('changing the scenes leaves alone what was done by hand', () => {
  const call = (contactId: string, offset: number | null = null) => ({ contactId, offset })
  // Crew stay, people follow their scenes, and a time of their own stays.
  expect(
    followScenes([call('crew'), call('ravi', 30), call('meera', 15)], [call('ravi', 30), call('meera', 30)], [call('ravi', 60), call('meera', 45), call('asha')], new Set()),
  ).toEqual([call('crew'), call('ravi', 60), call('meera', 15), call('asha')])
  expect(followScenes([call('ravi'), call('meera')], [call('ravi'), call('meera')], [], new Set(['meera']))).toEqual([call('meera')])
  // Taken off by hand, they do not come back.
  expect(followScenes([], [], [call('ravi')], new Set(['ravi']))).toEqual([])
  // A time set by hand stays, even while it happens to be the scene's.
  expect(followScenes([call('ravi', 30)], [call('ravi', 30)], [call('ravi', 75)], new Set(), new Set(['ravi']))).toEqual([call('ravi', 30)])
  // Saved without a scene that explains them, or at another time, they were chosen.
  expect(chosenBefore([call('crew'), call('ravi', 30), call('meera', 0)], [call('ravi', 60), call('meera')])).toEqual({
    people: ['crew'],
    times: ['crew', 'ravi'],
  })
  expect(changedTimes([call('ravi', 30), call('meera')], [call('ravi'), call('meera', 0), call('asha', 5)])).toEqual([
    { contactId: 'ravi', callOffset: null },
    { contactId: 'asha', callOffset: 5 },
  ])
})

test('times move with the event, also over midnight', () => {
  expect(lengthOf('22:00', '01:00')).toBe(180)
  expect(lengthOf('18:00', '')).toBeUndefined()
  expect(clockAt('22:00', 150)).toBe('00:30')
  expect(clockAt('00:30', -60)).toBe('23:30')
  expect(clockAt('18:00', null)).toBe('')
  expect(offsetAt('22:00', '01:00', '00:30', true)).toBe(150)
  expect(offsetAt('18:00', '21:00', '17:30', true)).toBe(-30)
  // Typing may pass through the start, so that must not empty the field.
  expect(clockAt('18:00', offsetAt('18:00', '21:00', '18:00', true))).toBe('18:00')
  expect(offsetAt('18:00', '21:00', '', true)).toBeNull()
  // Not possible, so it is kept as it is and reported.
  expect(isPossible(offsetAt('18:00', '21:00', '17:30', false), 180, false)).toBe(false)
  expect(isPossible(offsetAt('18:00', '21:00', '12:00', true), 180, true)).toBe(false)
  expect([-240, 179, null].map((offset) => isPossible(offset, 180, true))).toEqual([true, true, true])
  expect([-241, 180].map((offset) => isPossible(offset, 180, true))).toEqual([false, false])
})

test('scenes are kept in the order of the script', () => {
  expect(inScriptOrder([chosen(null), chosen('three'), chosen('one')], casting.scenes).map(({ lineId }) => lineId)).toEqual(['one', 'three', null])
})

test('your own call time is shown only when it is not the start', () => {
  const event = (callOffset: number | null, startsAt: string) => ({
    startsAt: '2027-01-12T22:00:00',
    called: [{ name: 'Asha', isYou: true, contactId: null, callOffset, startsAt, reply: null }],
  })
  expect(ownCallTime(event(null, '2027-01-12T22:00:00'))).toBeUndefined()
  expect(ownCallTime(event(150, '2027-01-13T00:30:00'))).toBe('12:30 am the next day')
})
