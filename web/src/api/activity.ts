import type { components } from './schema'
import { roleNames } from './organizations'

export type Activity = components['schemas']['ActivityResponse']

const role = (value: Activity['role']) => (value ? roleNames[value] : 'another role')
const inviteLink = ({ subject, role: invited }: Activity) =>
  `an invite link ${subject ? `for ${subject} ` : ''}(${role(invited)})`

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
}

/** What happened, to follow the name of the person who did it. */
export const describe = (entry: Activity) => sentences[entry.action](entry)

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
