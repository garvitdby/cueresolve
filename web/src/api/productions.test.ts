import { afterEach, expect, test, vi } from 'vitest'
import { formatRun, splitProductions, type Production } from './productions'

const production = (title: string, details: Partial<Production> = {}): Production => ({
  id: title,
  title,
  description: null,
  status: 'Planning',
  opensOn: null,
  closesOn: null,
  teamSize: 0,
  isYours: false,
  ...details,
})

afterEach(() => vi.unstubAllEnvs())

test.each(['America/Los_Angeles', 'UTC', 'Asia/Kolkata'])('dates do not move in %s', (timeZone) => {
  vi.stubEnv('TZ', timeZone)
  expect(formatRun({ opensOn: '2027-01-10', closesOn: '2027-01-12' })).toBe('10 Jan 2027 to 12 Jan 2027')
})

test('a run reads well with any dates missing', () => {
  expect(formatRun({ opensOn: '2027-01-10', closesOn: '2027-01-10' })).toBe('10 Jan 2027')
  expect(formatRun({ opensOn: '2027-01-10', closesOn: null })).toBe('Opens 10 Jan 2027')
  expect(formatRun({ opensOn: null, closesOn: '2027-01-10' })).toBe('Closes 10 Jan 2027')
  expect(formatRun({ opensOn: null, closesOn: null })).toBe('No dates yet')
})

test('current productions come by next opening, past ones by latest closing', () => {
  const { current, past } = splitProductions([
    production('undated'),
    production('later', { opensOn: '2027-03-01', status: 'InRehearsal' }),
    production('sooner', { opensOn: '2027-01-01', status: 'Running' }),
    production('cancelled', { status: 'Cancelled' }),
    production('older', { closesOn: '2025-01-01', status: 'Finished' }),
    production('newer', { opensOn: '2026-01-01', status: 'Finished' }),
  ])
  expect(current.map(({ title }) => title)).toEqual(['sooner', 'later', 'undated'])
  expect(past.map(({ title }) => title)).toEqual(['newer', 'older', 'cancelled'])
})
