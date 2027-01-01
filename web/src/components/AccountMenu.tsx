import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from '../api/client'
import { forgetDrafts } from '../api/drafts'
import { deleteAllShows } from '../api/offline'
import { useSession } from '../api/useSession'

export function AccountMenu() {
  const queryClient = useQueryClient()
  const user = useSession().data?.user
  const signOut = useMutation({
    mutationFn: async () => {
      const { response } = await api.POST('/api/auth/sign-out')
      if (!response.ok) throw new Error('Sign out failed')
    },
    // Drop everything the last person could see, not just their session.
    onSuccess: async () => {
      forgetDrafts()
      await deleteAllShows().catch(() => undefined)
      await queryClient.resetQueries()
    },
  })

  if (!user) return null
  return (
    <div className="flex min-w-0 items-center gap-4">
      <span className="truncate">{user.name}</span>
      <button
        type="button"
        onClick={() => signOut.mutate()}
        disabled={signOut.isPending}
        className="min-h-11 shrink-0 font-semibold underline underline-offset-4 focus-visible:outline-white"
      >
        {signOut.isError ? 'Try signing out again' : 'Sign out'}
      </button>
    </div>
  )
}
