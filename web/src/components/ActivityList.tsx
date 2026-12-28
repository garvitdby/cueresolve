import { useInfiniteQuery } from '@tanstack/react-query'
import { describe, groupByDay } from '../api/activity'
import { api } from '../api/client'
import { Button } from './Button'
import { LoadError } from './LoadError'

export function ActivityList({ organizationId, timeZone }: { organizationId: string; timeZone: string }) {
  const activity = useInfiniteQuery({
    queryKey: ['organizations', organizationId, 'activity'],
    initialPageParam: undefined as string | undefined,
    queryFn: async ({ pageParam }) => {
      const { data } = await api.GET('/api/orgs/{organizationId}/activity', {
        params: { path: { organizationId }, query: { before: pageParam } },
      })
      if (!data) throw new Error('Could not load the activity')
      return data
    },
    getNextPageParam: (page) => (page.hasMore ? page.entries.at(-1)?.id : undefined),
  })
  const entries = activity.data?.pages.flatMap((page) => page.entries)
  const formatTime = (at: string) =>
    new Date(at).toLocaleTimeString('en-IN', { hour: 'numeric', minute: '2-digit', timeZone })

  return (
    <section aria-labelledby="activity">
      <h2 id="activity" className="text-xl font-bold">
        Recent activity
      </h2>
      {!entries && activity.isError && <LoadError message="The activity did not load." onRetry={activity.refetch} />}
      {!entries && !activity.isError && <p role="status">Loading activity…</p>}
      {entries?.length === 0 && (
        <p className="mt-3 text-ink-soft">Nothing yet. Changes to members, invites and contacts will appear here.</p>
      )}
      {groupByDay(entries ?? [], timeZone).map(({ day, entries }) => (
        <div key={day} className="mt-5">
          <h3 className="font-semibold text-ink-soft">{day}</h3>
          <ul className="mt-1 divide-y divide-line border-y border-line">
            {entries.map((entry) => (
              <li key={entry.id} className="flex items-baseline justify-between gap-4 py-2">
                <p className="min-w-0 break-words">
                  <span className="font-semibold">{entry.actor}</span> {describe(entry)}
                </p>
                <time dateTime={entry.at} className="shrink-0 text-ink-soft tabular-nums">
                  {formatTime(entry.at)}
                </time>
              </li>
            ))}
          </ul>
        </div>
      ))}
      {activity.hasNextPage && (
        <Button
          look="secondary"
          className="mt-4"
          onClick={() => activity.fetchNextPage()}
          disabled={activity.isFetchingNextPage}
        >
          Show older
        </Button>
      )}
      {activity.isFetchNextPageError && (
        <p role="alert" className="mt-2 font-semibold text-danger">
          Older activity did not load. Please try again.
        </p>
      )}
    </section>
  )
}
