import type { components } from './schema'
import { roleNames } from './organizations'
import { formatDate } from './productions'
import { eventTypeNames } from './schedule'

export type Activity = components['schemas']['ActivityResponse']

const role = (value: Activity['role']) => (value ? roleNames[value] : 'another role')
const inviteLink = ({ subject, role: invited }: Activity) =>
  `an invite link ${subject ? `for ${subject} ` : ''}(${role(invited)})`

/** Such as "rehearsal for Hamlet on 12 Jan 2027". */
const event = ({ eventType, productionTitle, eventDate }: Activity) =>
  `${eventType ? eventTypeNames[eventType].toLowerCase() : 'event'} for ${productionTitle}${eventDate ? ` on ${formatDate(eventDate)}` : ''}`

/** One for every action: a missing one fails the build. */
const sentences: Record<Activity['action'], (entry: Activity) => string> = {
  OrganizationCreated: () => 'created the organization',
  MemberJoined: (entry) => `joined as ${role(entry.role)}`,
  MemberLeft: () => 'left',
  MemberRemoved: (entry) => `removed ${entry.subject}`,
  RoleChanged: (entry) => `changed ${entry.subject} from ${role(entry.previousRole)} to ${role(entry.role)}`,
  InviteCreated: (entry) => `created ${inviteLink(entry)}`,
  InviteRevoked: (entry) => `revoked ${inviteLink(entry)}`,
  ContactAdded: (entry) => `added ${entry.subject} to contacts`,
  ContactChanged: (entry) => `edited the contact ${entry.subject}`,
  ContactDeleted: (entry) => `deleted the contact ${entry.subject}`,
  ContactsMerged: (entry) => `merged two contacts into ${entry.subject}`,
  ContactsImported: (entry) => `imported ${entry.count} ${entry.count === 1 ? 'contact' : 'contacts'}`,
  ProductionCreated: (entry) => `created the production ${entry.productionTitle}`,
  ProductionChanged: (entry) => `edited the production ${entry.productionTitle}`,
  ProductionDeleted: (entry) => `deleted the production ${entry.productionTitle}`,
  TeamMemberAdded: (entry) => `added ${entry.subject} to ${entry.productionTitle}`,
  TeamMemberChanged: (entry) => `changed ${entry.subject}’s place in ${entry.productionTitle}`,
  TeamMemberRemoved: (entry) => `removed ${entry.subject} from ${entry.productionTitle}`,
  VenueAdded: (entry) => `added the venue ${entry.subject}`,
  VenueChanged: (entry) => `edited the venue ${entry.subject}`,
  VenueDeleted: (entry) => `deleted the venue ${entry.subject}`,
  EventScheduled: (entry) => `scheduled a ${event(entry)}`,
  EventsScheduled: ({ count, eventType, productionTitle, eventDate }) =>
    `scheduled ${count} ${eventType ? eventTypeNames[eventType].toLowerCase() : 'event'}s for ${productionTitle}${eventDate ? `, the first on ${formatDate(eventDate)}` : ''}`,
  EventChanged: (entry) => `edited the ${event(entry)}`,
  EventCancelled: (entry) => `cancelled the ${event(entry)}`,
  EventRestored: (entry) => `restored the ${event(entry)}`,
  EventDeleted: (entry) => `deleted the ${event(entry)}`,
  UnavailabilityAdded: (entry) => `added unavailable dates for ${entry.subject}`,
  UnavailabilityRemoved: (entry) => `removed unavailable dates for ${entry.subject}`,
  TaskAdded: (entry) => `added the task “${entry.subject}” to ${entry.productionTitle}`,
  TaskChanged: (entry) => `edited the task “${entry.subject}” in ${entry.productionTitle}`,
  TaskFinished: (entry) => `finished the task “${entry.subject}” in ${entry.productionTitle}`,
  TaskReopened: (entry) => `reopened the task “${entry.subject}” in ${entry.productionTitle}`,
  TaskDeleted: (entry) => `deleted the task “${entry.subject}” from ${entry.productionTitle}`,
  ScriptImported: (entry) => `imported a script draft for ${entry.productionTitle}`,
  ScriptPublished: (entry) => `published the script of ${entry.productionTitle}`,
  ScriptCorrected: (entry) => `corrected the script of ${entry.productionTitle}`,
  ScriptDraftDeleted: (entry) => `deleted a script draft for ${entry.productionTitle}`,
  PersonCast: (entry) => `cast ${entry.subject} in ${entry.productionTitle}`,
  PersonUncast: (entry) => `took ${entry.subject} off a part in ${entry.productionTitle}`,
  CastingChanged: (entry) => `edited the characters and scenes of ${entry.productionTitle}`,
  CuesChanged: (entry) => `edited the cues of ${entry.productionTitle}`,
  ScriptRestored: (entry) => `went back to an older script of ${entry.productionTitle}`,
  CallSheetShared: (entry) => `shared the call sheet of the ${event(entry)}`,
  CallSheetSharingStopped: (entry) => `stopped sharing the call sheet of the ${event(entry)}`,
  ReportChanged: (entry) => `worked on attendance or a report for ${entry.productionTitle}`,
  InventoryChanged: () => 'worked on the inventory',
  ItemRetired: (entry) => `retired ${entry.subject} from the inventory`,
  ItemRestored: (entry) => `brought ${entry.subject} back into use`,
  ItemDeleted: (entry) => `deleted ${entry.subject} from the inventory`,
  ItemsImported: (entry) => `imported ${entry.count} ${entry.count === 1 ? 'item' : 'items'} into the inventory`,
  ItemsLent: () => 'lent things from the inventory',
  ItemsTakenBack: () => 'took things back into the inventory',
  ItemsWrittenOff: (entry) => `wrote off ${entry.count} × ${entry.subject} as lost or broken`,
  ReservationsChanged: (entry) => `changed what is reserved for ${entry.productionTitle}`,
  StockCheckStarted: (entry) => `started a stock check of ${entry.subject ?? 'everything'}`,
  StockCheckAccepted: (entry) =>
    `accepted a stock check of ${entry.subject ?? 'everything'}, which changed ${entry.count} ${entry.count === 1 ? 'item' : 'items'}`,
  StockCheckDeleted: (entry) => `deleted a stock check of ${entry.subject ?? 'everything'}`,
  CallAnswered: (entry) => `entered who is coming to events for ${entry.productionTitle}`,
}

/**
 * What happened, to follow the name of the person who did it.
 * A page left open through a release can meet actions newer than itself.
 */
export const describe = (entry: Activity) => sentences[entry.action]?.(entry) ?? 'made a change'

/** Days follow the organization's clock, not the device's, so everyone sees the same ones. */
export function groupByDay(entries: Activity[], timeZone: string) {
  const format = new Intl.DateTimeFormat('en-IN', { dateStyle: 'full', timeZone })
  const days: { day: string; entries: Activity[] }[] = []
  for (const entry of entries) {
    const day = format.format(new Date(entry.at))
    const last = days.at(-1)
    if (last?.day === day) last.entries.push(entry)
    else days.push({ day, entries: [entry] })
  }
  return days
}
