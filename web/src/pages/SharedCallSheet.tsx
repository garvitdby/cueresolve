import { useQuery } from '@tanstack/react-query'
import { Link, useLocation } from 'react-router'
import { api } from '../api/client'
import { Button } from '../components/Button'
import { CallSheet } from '../components/CallSheet'
import { LoadError } from '../components/LoadError'

/** A call sheet opened from a link, without an account. The token stays in the address, so it can be opened again. */
export function SharedCallSheet() {
  const token = useLocation().hash.slice(1)
  const { data, isError, refetch } = useQuery({
    queryKey: ['shared-call-sheet', token],
    enabled: token !== '',
    queryFn: async () => {
      const { data, response } = await api.POST('/api/call-sheet', { body: { token } })
      if (response.status === 404 || response.status === 400) return null
      if (!data) throw new Error('Could not load the call sheet')
      return data
    },
  })

  if (!token || data === null) {
    return (
      <>
        <h1 className="text-3xl font-bold">This call sheet link does not work</h1>
        <p className="mt-3">It stops a day after the event, or when sharing was stopped. Ask your stage manager for a new one.</p>
      </>
    )
  }
  if (isError && !data) return <LoadError message="The call sheet did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading the call sheet. This can take a minute if the server was asleep.</p>

  return (
    <>
      <h1 className="sr-only">Call sheet</h1>
      <CallSheet sheet={data} />
      <div className="mt-4 flex flex-wrap items-center gap-3 print:hidden">
        {!data.isCancelled && (
          <Link
            to={`/orgs/${data.organizationId}/calendar/events/${data.eventId}`}
            className="inline-flex min-h-11 items-center rounded bg-cue px-4 font-semibold text-white"
          >
            Say if you’re coming
          </Link>
        )}
        <Button look="secondary" onClick={() => window.print()}>
          Print
        </Button>
      </div>
      {!data.isCancelled && (
        <p className="mt-3 max-w-prose text-ink-soft print:hidden">
          To answer here, you sign in and need to be a member of {data.organizationName}. Otherwise tell your stage manager.
        </p>
      )}
    </>
  )
}
