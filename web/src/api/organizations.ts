import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import type { components } from './schema'
import { useSession } from './useSession'

export type Role = components['schemas']['OrganizationRole']
export type Member = components['schemas']['MemberResponse']

export const roleNames: Record<Role, string> = {
  Admin: 'Admin',
  ProductionManager: 'Production manager',
  StageManager: 'Stage manager',
  BoxOffice: 'Box office',
  Cast: 'Cast',
  Crew: 'Crew',
}
export const roles = Object.keys(roleNames) as Role[]

/** The server enforces these; the app only uses them to hide what would be refused. */
export const canManageMembers = (role: Role) => role === 'Admin'
export const canViewContacts = (role: Role) => canManageContacts(role) || role === 'StageManager'
export const canManageContacts = (role: Role) => role === 'Admin' || role === 'ProductionManager'
export const canViewActivity = (role: Role) => role === 'Admin' || role === 'ProductionManager'
export const canManageInvites = (role: Role) => role === 'Admin' || role === 'ProductionManager'

/** Turns a failed request into a message for people, using the server's own reason when it gives one. */
export function failure(error: unknown, fallback: string): Error {
  const problem = error as { detail?: string | null; errors?: Record<string, string[]> } | undefined
  const invalid = Object.values(problem?.errors ?? {}).flat()
  return new Error(problem?.detail ?? (invalid.join(' ') || fallback))
}

export function useOrganizations() {
  const user = useSession().data?.user
  return useQuery({
    queryKey: ['organizations'],
    enabled: !!user,
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs')
      if (!data) throw new Error('Could not load your organizations')
      return data
    },
  })
}
