import { expect, test } from 'vitest'
import { describeBorrower, describeClaim, describePast, describeReturn, formatDays, type Claim, type PastLoan } from './lending'

test('a borrower is a person, a production or both', () => {
  expect(describeBorrower({ person: 'Ravi', production: 'Hamlet' })).toBe('Ravi, for Hamlet')
  expect(describeBorrower({ person: null, production: 'Hamlet' })).toBe('Hamlet')
  expect(describeBorrower({ person: null, production: null })).toBe('')
})

test('return dates say when something is overdue', () => {
  expect(describeReturn({ dueOn: '2027-01-09', isOverdue: false })).toBe('Due back 9 Jan 2027')
  expect(describeReturn({ dueOn: '2027-01-09', isOverdue: true })).toBe('Overdue, was due 9 Jan 2027')
  expect(describeReturn({ dueOn: null, isOverdue: false })).toBe('No return date')
  expect(formatDays('2027-01-09', '2027-01-09')).toBe('9 Jan 2027')
})

test('the history says how things came back', () => {
  const past: PastLoan = {
    id: '1', count: 2, lentOn: '2027-01-02', closedOn: '2027-01-09', isLost: false, production: null, person: null, condition: 'NeedsRepair', noteOut: null, noteBack: null,
  }
  expect(describePast(past)).toBe('Out 2 Jan 2027, came back 9 Jan 2027 (needs repair)')
  expect(describePast({ ...past, condition: 'Good' })).toBe('Out 2 Jan 2027, came back 9 Jan 2027')
  expect(describePast({ ...past, isLost: true, condition: null })).toBe('Out 2 Jan 2027, lost or broken 9 Jan 2027')
})

test('a conflict names who needs the same things', () => {
  const claim: Claim = { id: '1', isLoan: false, count: 8, production: 'Hamlet', person: null, from: '2027-01-03', to: '2027-01-09' }
  expect(describeClaim(claim)).toBe('8 reserved for Hamlet, 3 Jan 2027 to 9 Jan 2027')
  expect(describeClaim({ ...claim, isLoan: true, person: 'Ravi', to: null })).toBe('8 out with Ravi, for Hamlet, without a return date')
  expect(describeClaim({ ...claim, isLoan: true, production: null })).toBe('8 out, until 9 Jan 2027')
})
