import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import type { Role } from './organizations'
import type { components } from './schema'

export type Production = components['schemas']['ProductionResponse']
export type TeamEntry = components['schemas']['TeamEntryResponse']
export type ProductionStatus = components['schemas']['ProductionStatus']
export type Department = components['schemas']['Department']

export const statusNames: Record<ProductionStatus, string> = {
  Planning: 'Planning',
  InRehearsal: 'In rehearsal',
  Running: 'Running',
  Finished: 'Finished',
  Cancelled: 'Cancelled',
}
export const statuses = Object.keys(statusNames) as ProductionStatus[]

/** In the order a team is shown. */
export const departmentNames: Record<Department, string> = {
  Direction: 'Direction',
  Production: 'Production',
  StageManagement: 'Stage management',
  Cast: 'Cast',
  Lights: 'Lights',
  Sound: 'Sound',
  Set: 'Set',
  Props: 'Props',
  CostumeAndMakeUp: 'Costume and make-up',
  FrontOfHouse: 'Front of house',
}
export const departments = Object.keys(departmentNames) as Department[]

/** The server enforces these; the app only uses them to hide what would be refused. */
export const canManageProductions = (role: Role) => role === 'Admin' || role === 'ProductionManager'
export const canManageTeams = (role: Role) => canManageProductions(role) || role === 'StageManager'

export const productionsKey = (organizationId: string) => ['organizations', organizationId, 'productions']

export function useProductions(organizationId: string) {
  return useQuery({
    queryKey: productionsKey(organizationId),
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/productions', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load the productions')
      return data
    },
  })
}

/** Null when the production does not exist, or no longer does. */
export function useProduction(organizationId: string, productionId: string) {
  return useQuery({
    queryKey: [...productionsKey(organizationId), productionId],
    queryFn: async () => {
      const { data, response } = await api.GET('/api/orgs/{organizationId}/productions/{productionId}', {
        params: { path: { organizationId, productionId } },
      })
      if (response.status === 404) return null
      if (!data) throw new Error('Could not load the production')
      return data
    },
  })
}

// These are calendar dates, not moments. Reading and writing them in UTC keeps the device's clock from moving them.
const dateFormat = new Intl.DateTimeFormat('en-IN', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' })
export const formatDate = (date: string) => dateFormat.format(new Date(`${date}T00:00:00Z`))

export function formatRun({ opensOn, closesOn }: Pick<Production, 'opensOn' | 'closesOn'>) {
  if (opensOn && closesOn) return opensOn === closesOn ? formatDate(opensOn) : `${formatDate(opensOn)} to ${formatDate(closesOn)}`
  if (opensOn) return `Opens ${formatDate(opensOn)}`
  if (closesOn) return `Closes ${formatDate(closesOn)}`
  return 'No dates yet'
}

/** Current ones by what opens next, past ones by what closed last. Those without dates come last. */
export function splitProductions(productions: Production[]) {
  const isPast = ({ status }: Production) => status === 'Finished' || status === 'Cancelled'
  const start = ({ opensOn, closesOn }: Production) => opensOn ?? closesOn ?? '9999'
  const end = ({ opensOn, closesOn }: Production) => closesOn ?? opensOn ?? ''
  return {
    current: productions.filter((p) => !isPast(p)).sort((a, b) => start(a).localeCompare(start(b))),
    past: productions.filter(isPast).sort((a, b) => end(b).localeCompare(end(a))),
  }
}
