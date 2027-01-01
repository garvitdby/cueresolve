import { expect, test } from 'vitest'
import { closestTo, countAttendance, describeAttendance, editReport, endAfter, mergeEdits, minutesLate, taskFromNote, untilOpen } from './reports'

test('attendance is counted without the kinds nobody has', () => {
  expect(countAttendance([{ attendance: 'Present' }, { attendance: 'Present' }, { attendance: 'Late' }, { attendance: null }])).toBe(
    '2 present, 1 late, 1 not recorded',
  )
  expect(describeAttendance({ called: 1, present: 0, late: 0, absent: 0, excused: 1 })).toBe('1 excused')
  expect(countAttendance([])).toBe('Nobody called')
})

test('how late someone is comes from their own call', () => {
  expect(minutesLate('2027-01-12T18:00:00', '2027-01-12T21:00:00', '2027-01-12T18:20:45')).toBe(20)
  expect(minutesLate('2027-01-12T23:50:00', '2027-01-13T02:00:00', '2027-01-13T00:05:00')).toBe(15)
  // Recorded before their call, long after it, or when the event is over.
  expect(minutesLate('2027-01-12T18:00:00', '2027-01-12T21:00:00', '2027-01-12T17:50:00')).toBeNull()
  expect(minutesLate('2027-01-12T18:00:00', '2027-01-12T21:00:00', '2027-01-12T20:50:00')).toBeNull()
  expect(minutesLate('2027-01-12T20:30:00', '2027-01-12T21:00:00', '2027-01-12T21:10:00')).toBeNull()
})

test('actual times land on the right day', () => {
  expect(closestTo('2027-01-12T18:00:00', '17:50')).toBe('2027-01-12T17:50:00')
  expect(closestTo('2027-01-12T23:30:00', '00:20')).toBe('2027-01-13T00:20:00')
  expect(closestTo('2027-01-13T00:10:00', '23:55')).toBe('2027-01-12T23:55:00')
})

test('the actual end is after the start, however early it came', () => {
  expect(endAfter('2027-01-12T09:00:00', '10:00')).toBe('2027-01-12T10:00:00')
  expect(endAfter('2027-01-12T19:00:00', '00:20')).toBe('2027-01-13T00:20:00')
})

test('an early page looks again when the event opens, but not all the time', () => {
  expect(untilOpen('2027-01-12T18:00:00', '2027-01-12T17:55:00')).toBe(301_000)
  expect(untilOpen('2027-01-12T18:00:00', '2027-01-12T18:10:00')).toBe(30_000)
  expect(untilOpen('2027-03-12T18:00:00', '2027-01-12T18:10:00')).toBe(12 * 3_600_000)
})

test('edits follow the report around them', () => {
  const saved = { startedAt: null, endedAt: null, workDone: 'Scene 1', notes: null, incidents: null }
  // Typed and taken back: nothing is left that could erase what someone else writes.
  const typed = editReport(undefined, saved, 'incidents', 'x')
  expect(editReport(typed, saved, 'incidents', '')).toBeUndefined()

  const edits = editReport(undefined, saved, 'notes', 'Mine')!
  expect(mergeEdits({ ...saved, incidents: 'Theirs' }, edits)).toMatchObject({
    shown: { notes: 'Mine', incidents: 'Theirs' }, from: { notes: null, incidents: 'Theirs' }, clashes: [],
  })
  expect(mergeEdits({ ...saved, notes: 'Theirs' }, edits)).toMatchObject({ from: { notes: null }, to: { notes: 'Mine' }, clashes: ['notes'] })
  expect(editReport(edits, { ...saved, notes: 'Theirs' }, 'notes', 'Theirs')).toBeUndefined()
})

test('a long note becomes the note of its task', () => {
  expect(taskFromNote('Fix the\nlamp')).toEqual({ title: 'Fix the lamp', note: '' })
  const long = 'x'.repeat(201)
  expect(taskFromNote(long).title).toHaveLength(200)
  expect(taskFromNote(long).note).toBe(long)
})
