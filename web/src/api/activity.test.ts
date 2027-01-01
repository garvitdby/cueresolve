import { expect, test } from 'vitest'
import { describe, groupByDay, type Activity } from './activity'

const rehearsal = { productionTitle: 'Hamlet', eventType: 'Rehearsal', eventDate: '2027-01-12' } as const
const entry = (action: Activity['action'], details: Partial<Activity> = {}): Activity => ({
  id: '1',
  at: '2026-12-28T10:00:00Z',
  actor: 'Asha',
  action,
  subject: null,
  productionTitle: null,
  eventType: null,
  eventDate: null,
  previousRole: null,
  role: null,
  count: null,
  ...details,
})

test.each([
  [entry('OrganizationCreated'), 'created the organization'],
  [entry('MemberJoined', { role: 'Cast' }), 'joined as Cast'],
  [entry('MemberLeft'), 'left'],
  [entry('MemberRemoved', { subject: 'Ravi' }), 'removed Ravi'],
  [
    entry('RoleChanged', { subject: 'Ravi', previousRole: 'Cast', role: 'StageManager' }),
    'changed Ravi from Cast to Stage manager',
  ],
  [entry('InviteCreated', { role: 'Crew' }), 'created an invite link (Crew)'],
  [entry('InviteCreated', { role: 'Cast', subject: 'Ravi' }), 'created an invite link for Ravi (Cast)'],
  [entry('InviteRevoked', { role: 'Admin' }), 'revoked an invite link (Admin)'],
  [entry('ContactAdded', { subject: 'Ravi' }), 'added Ravi to contacts'],
  [entry('ContactChanged', { subject: 'Ravi' }), 'edited the contact Ravi'],
  [entry('ContactDeleted', { subject: 'Ravi' }), 'deleted the contact Ravi'],
  [entry('ContactsMerged', { subject: 'Ravi' }), 'merged two contacts into Ravi'],
  [entry('ContactsImported', { count: 1 }), 'imported 1 contact'],
  [entry('ContactsImported', { count: 42 }), 'imported 42 contacts'],
  [entry('ProductionCreated', { productionTitle: 'Hamlet' }), 'created the production Hamlet'],
  [entry('ProductionChanged', { productionTitle: 'Hamlet' }), 'edited the production Hamlet'],
  [entry('ProductionDeleted', { productionTitle: 'Hamlet' }), 'deleted the production Hamlet'],
  [entry('TeamMemberAdded', { subject: 'Ravi', productionTitle: 'Hamlet' }), 'added Ravi to Hamlet'],
  [entry('TeamMemberChanged', { subject: 'Ravi', productionTitle: 'Hamlet' }), 'changed Ravi’s place in Hamlet'],
  [entry('TeamMemberRemoved', { subject: 'Ravi', productionTitle: 'Hamlet' }), 'removed Ravi from Hamlet'],
  [entry('VenueAdded', { subject: 'Main Hall' }), 'added the venue Main Hall'],
  [entry('VenueChanged', { subject: 'Main Hall' }), 'edited the venue Main Hall'],
  [entry('VenueDeleted', { subject: 'Main Hall' }), 'deleted the venue Main Hall'],
  [entry('EventScheduled', rehearsal), 'scheduled a rehearsal for Hamlet on 12 Jan 2027'],
  [entry('EventsScheduled', { ...rehearsal, count: 12 }), 'scheduled 12 rehearsals for Hamlet, the first on 12 Jan 2027'],
  [entry('EventChanged', { ...rehearsal, eventType: 'WorkCall' }), 'edited the work call for Hamlet on 12 Jan 2027'],
  [entry('EventCancelled', rehearsal), 'cancelled the rehearsal for Hamlet on 12 Jan 2027'],
  [entry('EventRestored', rehearsal), 'restored the rehearsal for Hamlet on 12 Jan 2027'],
  [entry('EventDeleted', rehearsal), 'deleted the rehearsal for Hamlet on 12 Jan 2027'],
  [entry('UnavailabilityAdded', { subject: 'Ravi' }), 'added unavailable dates for Ravi'],
  [entry('UnavailabilityRemoved', { subject: 'Ravi' }), 'removed unavailable dates for Ravi'],
  [entry('TaskAdded', { subject: 'Sword', productionTitle: 'Hamlet' }), 'added the task “Sword” to Hamlet'],
  [entry('TaskChanged', { subject: 'Sword', productionTitle: 'Hamlet' }), 'edited the task “Sword” in Hamlet'],
  [entry('TaskFinished', { subject: 'Sword', productionTitle: 'Hamlet' }), 'finished the task “Sword” in Hamlet'],
  [entry('TaskReopened', { subject: 'Sword', productionTitle: 'Hamlet' }), 'reopened the task “Sword” in Hamlet'],
  [entry('TaskDeleted', { subject: 'Sword', productionTitle: 'Hamlet' }), 'deleted the task “Sword” from Hamlet'],
  [entry('ScriptImported', { productionTitle: 'Hamlet' }), 'imported a script draft for Hamlet'],
  [entry('ScriptPublished', { productionTitle: 'Hamlet' }), 'published the script of Hamlet'],
  [entry('ScriptCorrected', { productionTitle: 'Hamlet' }), 'corrected the script of Hamlet'],
  [entry('ScriptDraftDeleted', { productionTitle: 'Hamlet' }), 'deleted a script draft for Hamlet'],
  [entry('PersonCast', { subject: 'Ravi', productionTitle: 'Hamlet' }), 'cast Ravi in Hamlet'],
  [entry('PersonUncast', { subject: 'Ravi', productionTitle: 'Hamlet' }), 'took Ravi off a part in Hamlet'],
  [entry('CastingChanged', { productionTitle: 'Hamlet' }), 'edited the characters and scenes of Hamlet'],
  [entry('CuesChanged', { productionTitle: 'Hamlet' }), 'edited the cues of Hamlet'],
  [entry('ScriptRestored', { productionTitle: 'Hamlet' }), 'went back to an older script of Hamlet'],
])('$0.action reads as "$1"', (activity, sentence) => {
  expect(describe(activity)).toBe(sentence)
})

test('days change at midnight in the organization, not in UTC', () => {
  // 18:30 UTC is midnight in India.
  const entries = ['2026-12-28T18:30:00Z', '2026-12-28T18:29:59Z', '2026-12-27T18:30:00Z'].map((at) =>
    entry('MemberLeft', { at }),
  )
  expect(groupByDay(entries, 'Asia/Kolkata').map(({ entries }) => entries.length)).toEqual([1, 2])
  expect(groupByDay(entries, 'UTC').map(({ entries }) => entries.length)).toEqual([2, 1])
})

test('an action newer than this page still reads as something', () => {
  expect(describe(entry('SomethingNew' as Activity['action']))).toBe('made a change')
})
