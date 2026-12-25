import { useQuery } from '@tanstack/react-query'
import { api } from './client'

/** Who is signed in. Keeps retrying for about a minute because the free API host may be waking up. */
export function useSession() {
  return useQuery({
    queryKey: ['session'],
    queryFn: async () => {
      const { data } = await api.GET('/api/auth/session')
      if (!data) throw new Error('Server unavailable')
      return data
    },
    retry: 12,
    retryDelay: 5000,
  })
}
