import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { api } from '../api/client'
import { Button } from './Button'
import { ConfirmDialog } from './ConfirmDialog'
import { CopyLink } from './CopyLink'
import { LoadError } from './LoadError'

const formatDay = (date: string) =>
  new Date(date).toLocaleDateString('en-IN', { day: 'numeric', month: 'long', year: 'numeric' })

/** The private link that shows your own events in a phone calendar. */
export function PhoneCalendar({ organizationId }: { organizationId: string }) {
  const params = { path: { organizationId } }
  const queryKey = ['organizations', organizationId, 'calendar-feed']
  const queryClient = useQueryClient()
  const [asking, setAsking] = useState<'replace' | 'turnOff'>()
  const { data, isError, refetch } = useQuery({
    queryKey,
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/calendar-feed', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load your calendar link')
      return data
    },
  })
  // Uses the answer itself instead of loading again, so a new link shows even if the connection drops right after.
  const settle = async (feed: NonNullable<typeof data>) => {
    await queryClient.cancelQueries({ queryKey })
    queryClient.setQueryData(queryKey, feed)
    setAsking(undefined)
  }
  const create = useMutation({
    mutationFn: async () => {
      const { data } = await api.POST('/api/orgs/{organizationId}/calendar-feed', { params })
      if (!data) throw new Error('The link did not arrive')
      return data
    },
    onSuccess: ({ id, createdAt }) => settle({ id, createdAt }),
    // It may have been saved although the answer was lost.
    onError: () => void queryClient.invalidateQueries({ queryKey }),
  })
  const turnOff = useMutation({
    mutationFn: async () => {
      const { response } = await api.DELETE('/api/orgs/{organizationId}/calendar-feed', { params })
      if (!response.ok) throw new Error('The link was not turned off')
    },
    onSuccess: () => settle({ id: null, createdAt: null }),
    onError: () => void queryClient.invalidateQueries({ queryKey }),
  })
  const ask = (what: 'replace' | 'turnOff') => {
    turnOff.reset()
    if (create.isError) create.reset()
    setAsking(what)
  }
  const close = () => setAsking(undefined)
  // Hidden once the link was replaced or turned off, which can also happen on another device.
  const address =
    create.data && create.data.id === data?.id && `${window.location.host}/api/calendar.ics?key=${create.data.token}`

  return (
    <section aria-labelledby="phone-calendar" className="mt-10 max-w-prose">
      <h3 id="phone-calendar" className="text-xl font-bold">
        In your phone calendar
      </h3>
      <p className="mt-3">
        A private link shows these events in Google Calendar or on an iPhone. Anyone who has the link can see them, so keep it to
        yourself.
      </p>
      <p className="mt-3">
        Phones look for changes when they choose to, and Google can take a day. For last-minute changes, check here or ask your
        stage manager.
      </p>
      {isError && !data && <LoadError message="Your calendar link did not load." onRetry={refetch} />}
      {!data && !isError && (
        <p role="status" className="mt-4">
          Loading your calendar link…
        </p>
      )}
      {data && !data.createdAt && (
        <Button onClick={() => create.mutate()} disabled={create.isPending} className="mt-4">
          Make a link
        </Button>
      )}
      {create.isError && !asking && (
        <p role="alert" className="mt-3 font-semibold text-danger">
          The link did not arrive. Please try again.
        </p>
      )}
      {address && (
        <CopyLink key={address} label="Your calendar link" link={`https://${address}`}>
          <a
            href={`webcal://${address}`}
            className="inline-flex min-h-11 items-center rounded border border-ink-soft px-4 font-semibold"
          >
            Open on iPhone or iPad
          </a>
        </CopyLink>
      )}
      {address && (
        <>
          <h4 className="mt-5 font-bold">Google Calendar, also for Android</h4>
          <ol className="mt-1 list-decimal pl-6">
            <li>
              Copy the link and open{' '}
              <a
                href="https://calendar.google.com/calendar/r/settings/addbyurl"
                target="_blank"
                rel="noreferrer"
                className="text-cue underline underline-offset-4"
              >
                Add calendar from URL
              </a>{' '}
              on a computer. The phone app cannot add links.
            </li>
            <li>Paste the link and choose Add calendar.</li>
            <li>On your phone, open the Google Calendar app settings and turn the new calendar on if it does not show.</li>
          </ol>
        </>
      )}
      {data?.createdAt && (
        <>
          <p className="mt-4">Your link has been on since {formatDay(data.createdAt)}.</p>
          <div className="mt-3 flex flex-wrap gap-3">
            <Button look="secondary" onClick={() => ask('replace')}>
              Make a new link
            </Button>
            <Button look="secondary" onClick={() => ask('turnOff')}>
              Turn off
            </Button>
          </div>
        </>
      )}
      {asking === 'replace' && (
        <ConfirmDialog
          title="Make a new link?"
          action="Make a new link"
          isPending={create.isPending}
          error={
            create.isError ? 'The new link did not arrive, and the old one may have stopped working. Please try again.' : undefined
          }
          onConfirm={() => create.mutate()}
          onClose={close}
        >
          <p>The link you have now stops working. Add the new one wherever you used it.</p>
        </ConfirmDialog>
      )}
      {asking === 'turnOff' && (
        <ConfirmDialog
          title="Turn off your calendar link?"
          action="Turn off"
          isDanger
          isPending={turnOff.isPending}
          error={turnOff.isError ? 'We could not confirm that the link is off. Please try again.' : undefined}
          onConfirm={() => turnOff.mutate()}
          onClose={close}
        >
          <p>Calendars that use it get no more changes. Remove the calendar there too, because it may keep showing old events.</p>
        </ConfirmDialog>
      )}
    </section>
  )
}
