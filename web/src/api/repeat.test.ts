import { expect, test } from 'vitest'
import { lastRepeatDay, repeatDays, weekdayOf } from './repeat'

test('repeats cross month and year ends', () => {
  expect(repeatDays('2027-12-28', '2028-01-06', ['Tuesday', 'Thursday'])).toEqual([
    '2027-12-28',
    '2027-12-30',
    '2028-01-04',
    '2028-01-06',
  ])
  expect(repeatDays('2028-02-28', '2028-03-01', ['Monday', 'Tuesday', 'Wednesday'])).toHaveLength(3)
})

test('the first day counts only on a chosen weekday', () => {
  expect(weekdayOf('2027-01-12')).toBe('Tuesday')
  expect(weekdayOf('2027-01-17')).toBe('Sunday')
  expect(repeatDays('2027-01-12', '2027-01-20', ['Wednesday'])).toEqual(['2027-01-13', '2027-01-20'])
})

test('nothing repeats without weekdays, backwards or on a half-typed date', () => {
  expect(repeatDays('2027-01-12', '2027-02-12', [])).toEqual([])
  expect(repeatDays('2027-01-12', '2027-01-05', ['Tuesday'])).toEqual([])
  expect(repeatDays('', '2027-01-12', ['Tuesday'])).toEqual([])
  expect(repeatDays('2027-01-12', '', ['Tuesday'])).toEqual([])
  expect(weekdayOf('')).toBeUndefined()
  expect(lastRepeatDay('12027-01-01')).toBeUndefined()
})

test('repeats stop after 26 weeks', () => {
  expect(lastRepeatDay('2027-01-12')).toBe('2027-07-13')
  expect(repeatDays('2027-01-12', '2029-01-01', ['Tuesday'])).toHaveLength(27)
})
