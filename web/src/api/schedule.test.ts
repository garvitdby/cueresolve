import { afterEach, expect, test, vi } from 'vitest'
import { addDays, endsNextDay, formatDay, formatTimes, groupByMonth, toTimes, wallNow } from './schedule'

afterEach(() => vi.unstubAllEnvs())

test.each(['America/Los_Angeles', 'UTC', 'Asia/Kolkata', 'Pacific/Auckland'])('times do not move in %s', (timeZone) => {
  vi.stubEnv('TZ', timeZone)
  const event = { startsAt: '2027-01-12T18:00:00', endsAt: '2027-01-12T21:30:00' }
  expect(formatDay(event.startsAt)).toBe('Tue, 12 Jan 2027')
  expect(formatTimes(event)).toBe('6:00 pm to 9:30 pm')
  expect(wallNow('Asia/Kolkata', new Date('2027-01-11T20:00:00Z'))).toBe('2027-01-12T01:30:00')
  expect(addDays('2027-02-28', 1)).toBe('2027-03-01')
  const starts = ['2026-01-31T23:30:00', '2026-02-01T00:30:00', '2026-02-28T18:00:00', '2027-02-01T18:00:00']
  expect(groupByMonth(starts.map((startsAt) => ({ startsAt }))).map(({ month, events }) => [month, events.length])).toEqual([
    ['January 2026', 1],
    ['February 2026', 2],
    ['February 2027', 1],
  ])
})

test('an end past midnight is on the next day', () => {
  expect(formatTimes({ startsAt: '2027-01-12T22:00:00', endsAt: '2027-01-13T02:00:00' })).toBe(
    '10:00 pm to 2:00 am the next day',
  )
  expect(toTimes('2027-12-31', '22:00', '02:00')).toEqual({
    startsAt: '2027-12-31T22:00:00',
    endsAt: '2028-01-01T02:00:00',
  })
  expect(toTimes('2027-01-12', '18:00', '21:00').endsAt).toBe('2027-01-12T21:00:00')
  expect(endsNextDay('18:00', '18:00')).toBe(false)
  expect(endsNextDay('18:00', '')).toBe(false)
})

test('midnight is written as 00, not 24', () => {
  expect(wallNow('Asia/Kolkata', new Date('2027-01-11T18:30:00Z'))).toBe('2027-01-12T00:00:00')
})
