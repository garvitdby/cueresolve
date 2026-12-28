import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import type { components } from './schema'

export type Contact = components['schemas']['ContactResponse']

export const contactsKey = (organizationId: string) => ['organizations', organizationId, 'contacts']

export function useContacts(organizationId: string) {
  return useQuery({
    queryKey: contactsKey(organizationId),
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/contacts', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load the contacts')
      return data
    },
  })
}

/** 98765 43210 is easier to read and check than +919876543210. */
export const formatPhone = (phone: string) => phone.replace(/^\+91(\d{5})(\d{5})$/, '+91 $1 $2')

/** Roughly the server's own clean-up, for spotting a repeat while typing. */
export const phoneKey = (phone: string) => phone.replace(/\D/g, '').slice(-10)
