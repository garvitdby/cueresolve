import { expect, test } from 'vitest'
import { describeDates, isOver } from './availability'
import { ConflictError, describeConflict, eventFailure, type Conflict } from './schedule'

const allDay = { startTime: null, endTime: null, weekdays: [] }

test('unavailable dates read as a sentence', () => {
  const day = '2027-01-12'
  expect(describeDates({ ...allDay, firstDay: day, lastDay: day })).toBe('Tue, 12 Jan 2027')
  expect(describeDates({ ...allDay, firstDay: day, lastDay: '2027-01-14' })).toBe('Tue, 12 Jan 2027 to Thu, 14 Jan 2027')
  const morning = { startTime: '10:00:00', endTime: '16:00:00' }
  expect(describeDates({ ...morning, weekdays: [], firstDay: day, lastDay: day })).toBe('Tue, 12 Jan 2027, 10:00 am to 4:00 pm')
  expect(describeDates({ ...morning, weekdays: ['Monday'], firstDay: day, lastDay: null })).toBe(
    'Every Monday, 10:00 am to 4:00 pm, from 12 Jan 2027',
  )
  expect(
    describeDates({ ...allDay, weekdays: ['Monday', 'Wednesday', 'Friday'], firstDay: day, lastDay: '2027-03-31' }),
  ).toBe('Every Monday, Wednesday and Friday, from 12 Jan 2027 to 31 Mar 2027')
})

test('dates are over the day after the last one', () => {
  expect(isOver({ lastDay: '2027-01-12' }, '2027-01-12')).toBe(false)
  expect(isOver({ lastDay: '2027-01-12' }, '2027-01-13')).toBe(true)
  expect(isOver({ lastDay: null }, '2099-01-01')).toBe(false)
})

const away: Conflict = {
  contactId: '1',
  name: 'Ravi',
  kind: 'Unavailable',
  startsAt: null,
  endsAt: null,
  productionTitle: null,
  eventType: null,
  isOverridden: false,
}
const times = { startsAt: '2027-01-12T18:00:00', endsAt: '2027-01-12T21:00:00' }

test('conflicts say what is in the way', () => {
  expect(describeConflict(away)).toBe('Ravi is unavailable')
  expect(describeConflict({ ...away, ...times })).toBe('Ravi is unavailable, 6:00 pm to 9:00 pm')
  expect(
    describeConflict({ ...away, ...times, kind: 'OtherEvent', productionTitle: 'Hamlet', eventType: 'WorkCall' }),
  ).toBe('Ravi is called to a work call for Hamlet, 6:00 pm to 9:00 pm')
})

test('only a refusal that lists people can be overridden', () => {
  const refused = eventFailure({ detail: 'Ravi is not free at this time.', conflicts: [away] }, 'Failed')
  expect(refused).toBeInstanceOf(ConflictError)
  expect((refused as ConflictError).conflicts).toEqual([away])
  const booked = eventFailure({ detail: 'Main Hall is already booked.' }, 'Failed')
  expect(booked).not.toBeInstanceOf(ConflictError)
  expect(booked.message).toBe('Main Hall is already booked.')
  expect(eventFailure(undefined, 'Failed').message).toBe('Failed')
})
