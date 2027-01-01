import { expect, test } from 'vitest'
import { closestTo, countAttendance, describeAttendance, minutesLate, taskFromNote } from './reports'

test('attendance is counted without the kinds nobody has', () => {
  expect(countAttendance([{ attendance: 'Present' }, { attendance: 'Present' }, { attendance: 'Late' }, { attendance: null }])).toBe(
    '2 present, 1 late, 1 not recorded',
  )
  expect(describeAttendance({ called: 1, present: 0, late: 0, absent: 0, excused: 1 })).toBe('1 excused')
  expect(countAttendance([])).toBe('Nobody called')
})

test('how late someone is comes from their own call', () => {
  expect(minutesLate('2027-01-12T18:00:00', '2027-01-12T18:20:45')).toBe(20)
  expect(minutesLate('2027-01-12T23:50:00', '2027-01-13T00:05:00')).toBe(15)
  // Recorded before their call, or the day after.
  expect(minutesLate('2027-01-12T18:00:00', '2027-01-12T17:50:00')).toBeNull()
  expect(minutesLate('2027-01-12T18:00:00', '2027-01-13T18:20:00')).toBeNull()
})

test('actual times land on the right day', () => {
  expect(closestTo('2027-01-12T18:00:00', '17:50')).toBe('2027-01-12T17:50:00')
  expect(closestTo('2027-01-12T23:30:00', '00:20')).toBe('2027-01-13T00:20:00')
  expect(closestTo('2027-01-13T00:10:00', '23:55')).toBe('2027-01-12T23:55:00')
})

test('a long note becomes the note of its task', () => {
  expect(taskFromNote('Fix the\nlamp')).toEqual({ title: 'Fix the lamp', note: '' })
  const long = 'x'.repeat(201)
  expect(taskFromNote(long).title).toHaveLength(200)
  expect(taskFromNote(long).note).toBe(long)
})
