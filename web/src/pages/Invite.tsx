import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { api } from '../api/client'
import { roleNames } from '../api/organizations'
import { useSession } from '../api/useSession'
import { Button } from '../components/Button'
import { LoadError } from '../components/LoadError'
import { SignIn } from '../components/SignIn'

const STORAGE_KEY = 'invite-token'

/** Takes the token out of the address bar and keeps it in this tab while the person visits Google. */
function useInviteToken() {
  const { hash } = useLocation()
  const navigate = useNavigate()
  const fromLink = hash.slice(1)

  useEffect(() => {
    if (!fromLink) return
    sessionStorage.setItem(STORAGE_KEY, fromLink)
    navigate('/invite', { replace: true })
  }, [fromLink, navigate])

  return fromLink || sessionStorage.getItem(STORAGE_KEY)
}

export function Invite() {
  const token = useInviteToken()
  const session = useSession()
  const queryClient = useQueryClient()
  const navigate = useNavigate()

  const preview = useQuery({
    queryKey: ['invite', token],
    // The session answers first, so the server is known to be awake.
    enabled: !!token && !!session.data,
    queryFn: async () => {
      const { data, response } = await api.POST('/api/invites/preview', { body: { token: token! } })
      if (response.status === 404) return null
      if (!data) throw new Error('Could not check the invite')
      return data
    },
  })
  const accept = useMutation({
    mutationFn: async () => {
      const { data, response } = await api.POST('/api/invites/accept', { body: { token: token! } })
      if (response.status === 404) return null
      if (!data) throw new Error('Joining did not work. Please try again.')
      return data
    },
    onSuccess: async (joined) => {
      if (!joined) return queryClient.setQueryData(['invite', token], null)
      sessionStorage.removeItem(STORAGE_KEY)
      await queryClient.invalidateQueries({ queryKey: ['organizations'] })
      navigate(`/orgs/${joined.organizationId}`, { replace: true })
    },
  })

  if (session.isError) return <LoadError message="The server did not respond." onRetry={session.refetch} />
  if (preview.isError) return <LoadError message="The invite could not be checked." onRetry={preview.refetch} />
  if (!token || preview.data === null) {
    return (
      <>
        <h1 className="text-3xl font-bold">This invite link does not work</h1>
        <p className="mt-3">
          It may have expired, been used up or been cancelled. Ask the person who sent it for a new one.
        </p>
      </>
    )
  }
  if (!preview.data) return <p role="status">Checking your invite. This can take a minute if the server was asleep.</p>

  return (
    <>
      <h1 className="text-3xl font-bold break-words sm:text-4xl">Join {preview.data.organizationName}</h1>
      <p className="mt-3 mb-6 text-lg">You are invited as {roleNames[preview.data.role]}.</p>
      {session.data?.user ? (
        <>
          <p className="mb-4 break-words">You are signed in as {session.data.user.email}.</p>
          <Button onClick={() => accept.mutate()} disabled={accept.isPending}>
            Join
          </Button>
          {accept.isError && (
            <p role="alert" className="mt-3 font-semibold text-danger">
              {accept.error.message}
            </p>
          )}
        </>
      ) : (
        <SignIn returnUrl="/invite" />
      )}
    </>
  )
}
