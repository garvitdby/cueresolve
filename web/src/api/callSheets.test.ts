import { expect, test } from 'vitest'
import { countReplies, jobOf, shareText, type CallSheet } from './callSheets'

const person = { name: 'Asha', startsAt: '2027-01-12T18:00:00', characters: [], departments: [] }

test('people are shown by their characters, and otherwise by their departments', () => {
  const characters = [{ name: 'सीता', part: 'Main' as const }, { name: 'Ram', part: 'Understudy' as const }]
  expect(jobOf({ ...person, characters, departments: ['Cast', 'Lights'] })).toBe('सीता, Ram (understudy)')
  expect(jobOf({ ...person, departments: ['Lights', 'StageManagement'] })).toBe('Lights, Stage management')
  expect(jobOf(person)).toBe('')
})

test('the message says what, when and where', () => {
  const sheet: CallSheet = {
    organizationId: '', organizationName: 'Asmita', eventId: '', productionTitle: 'Mela', type: 'Rehearsal', title: 'Act 1',
    startsAt: '2027-01-12T18:00:00', endsAt: '2027-01-12T21:00:00', venueName: 'Main Hall', venueAddress: null, note: 'Private?',
    isCancelled: false, scenes: [], people: [],
  }
  expect(shareText(sheet, 'https://x/call-sheet#t')).toBe(
    'Call sheet: Mela, Rehearsal, Act 1\nTue, 12 Jan 2027, 6:00 pm to 9:00 pm\nMain Hall\nhttps://x/call-sheet#t',
  )
  expect(shareText({ ...sheet, isCancelled: true }, '')).toMatch(/^CANCELLED/)
})

test('answers are counted, and who is not coming is named', () => {
  const call = (name: string, reply: 'Confirmed' | 'Declined' | null) => ({ name, reply, isYou: false, contactId: name, startsAt: '', callOffset: null })
  expect(countReplies([call('Asha', 'Confirmed'), call('Ravi', 'Declined'), call('Dev', null)])).toBe('1 coming, 1 not coming (Ravi), 1 not answered')
  expect(countReplies([call('Asha', 'Confirmed')])).toBe('1 coming')
})
