import { useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { api } from '../api/client'

const SLOW_AFTER_MS = 2500

/** The free API host sleeps when idle and takes about a minute to start, so say so instead of just spinning. */
export function ServerStatus() {
  const { data, isError, refetch } = useQuery({
    queryKey: ['status'],
    queryFn: async () => {
      const { data } = await api.GET('/api/status')
      if (!data) throw new Error('Server unavailable')
      return data
    },
    retry: 12,
    retryDelay: 5000,
  })

  const isWaiting = !data && !isError
  const [isSlow, setIsSlow] = useState(false)
  useEffect(() => {
    if (!isWaiting) return
    const timer = setTimeout(() => setIsSlow(true), SLOW_AFTER_MS)
    return () => {
      clearTimeout(timer)
      setIsSlow(false)
    }
  }, [isWaiting])

  return (
    <div role="status" className="flex min-h-14 flex-wrap items-center gap-x-3 gap-y-2">
      <div className="flex items-center gap-x-3">
        <span
          aria-hidden
          className={`size-3 shrink-0 ${data ? 'bg-tape-green' : isError ? 'bg-tape-pink' : 'bg-tape-yellow motion-safe:animate-pulse'}`}
        />
        {data && (
          <p>
            Connected. Database time is{' '}
            <time dateTime={data.databaseTime} className="font-semibold tabular-nums">
              {new Date(data.databaseTime).toLocaleTimeString('en-IN', {
                timeZone: 'Asia/Kolkata',
                hour: 'numeric',
                minute: '2-digit',
              })}
            </time>{' '}
            in India.
          </p>
        )}
        {isWaiting && (
          <p>{isSlow ? 'Waking the server. This takes about a minute after a quiet spell.' : 'Connecting…'}</p>
        )}
        {isError && <p>The server did not respond. Check your connection, then try again.</p>}
      </div>
      {isError && (
        <button
          type="button"
          onClick={() => refetch()}
          className="min-h-11 rounded bg-cue px-4 font-semibold text-white"
        >
          Try again
        </button>
      )}
    </div>
  )
}
