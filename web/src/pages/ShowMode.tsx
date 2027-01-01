import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import { useParams } from 'react-router'
import { canSave, deleteShow, readShow, renewShell, saveShow } from '../api/offline'
import { fetchShow, followPlace, recallPlace, type Show } from '../api/show'
import { LoadError } from '../components/LoadError'
import { ShowStage } from '../components/ShowStage'
import { SignIn } from '../components/SignIn'

const time = new Intl.DateTimeFormat('en-IN', { dateStyle: 'medium', timeStyle: 'short' })

const isSame = (a: Show, b?: Show) => JSON.stringify(a) === JSON.stringify(b)

/** Runs a show from this device. Once a show is open, only the person in front of it can change what it says. */
export function ShowMode() {
  const { orgId: organizationId = '', productionId = '' } = useParams()
  const key = [organizationId, productionId]
  const queryClient = useQueryClient()
  const latestKey = ['show-latest', ...key]
  const saved = useQuery({
    queryKey: ['show-saved', ...key],
    queryFn: () => readShow(organizationId, productionId),
    networkMode: 'always',
    staleTime: Infinity,
    retry: false,
  })
  const latest = useQuery({
    queryKey: latestKey,
    queryFn: () => fetchShow(organizationId, productionId),
    // Browsers are often wrong about being online, so it is simply tried.
    networkMode: 'always',
    staleTime: Infinity,
    refetchOnReconnect: 'always',
    // The server may be waking up.
    retry: 10,
    retryDelay: 5000,
  })
  // Lines, cues and the place in them only change together. Every change starts the stage anew.
  const [stage, setStage] = useState<{ show: Show; start: number; revision: number }>()
  const [isMenuOpen, setIsMenuOpen] = useState(false)
  const place = useRef(0)
  const shown = stage?.show
  const copy = saved.data?.saved
  const now = latest.data

  const isForeign = !!copy && now?.state === 'ready' && now.userId !== copy.userId
  const isGone = now?.state === 'gone'
  const mustDelete = !!copy && (isForeign || isGone)
  const refetchSaved = saved.refetch
  useEffect(() => {
    if (mustDelete) void deleteShow(organizationId, productionId).then(() => refetchSaved())
  }, [mustDelete, organizationId, productionId, refetchSaved])

  // Nothing arrives by itself after this, except when the copy belonged to someone else.
  const first = saved.isPending ? undefined : copy && !isForeign ? copy.show : now?.state === 'ready' ? now.show : undefined
  if (first && (!stage || (isForeign && shown === copy.show)))
    setStage({ show: first, start: stage ? 0 : recallPlace(productionId, first.lines), revision: (stage?.revision ?? 0) + 1 })

  // A device with a saved show opens every show with the code it stored then. This brings the next opening up to date, and
  // leaves this one alone. It asks nothing of the server, so that even code too old to talk to it is replaced.
  useEffect(() => void renewShell().catch(() => undefined), [])

  const save = useMutation({
    networkMode: 'always',
    mutationFn: async () => {
      // Asked once, so that without a network the answer comes at once.
      const data = await fetchShow(organizationId, productionId).catch(() => {
        throw new Error('The server did not respond. It may be waking up, so try again in a minute.')
      })
      await queryClient.cancelQueries({ queryKey: latestKey })
      queryClient.setQueryData(latestKey, data)
      if (data.state === 'signedOut') throw new Error('You are signed out. Sign in on the site, then save it here.')
      if (data.state !== 'ready') throw new Error('There is no published script any more.')
      // First, because the changes are wanted even when there is no room to store them.
      if (stage && !isSame(data.show, stage.show))
        setStage({ show: data.show, start: followPlace(stage.show.lines, place.current, data.show.lines), revision: stage.revision + 1 })
      if (canSave()) await saveShow(organizationId, productionId, { userId: data.userId, savedAt: new Date().toISOString(), show: data.show })
      await saved.refetch()
    },
  })

  useLayoutEffect(() => {
    document.documentElement.classList.add('show')
    return () => document.documentElement.classList.remove('show')
  }, [])

  const leave = `/orgs/${organizationId}/productions/${productionId}/cues`
  if (!stage || !shown || isGone) {
    return (
      <main className="grid min-h-dvh content-center justify-items-start gap-4 p-6">
        <h1 className="text-2xl font-bold">Show mode</h1>
        {isGone && <p>This show was deleted, or you can no longer see it.</p>}
        {now?.state === 'unpublished' && <p>There is no published script yet.</p>}
        {now?.state === 'signedOut' && (
          <>
            <p>No copy is saved on this device. Sign in to open the show.</p>
            <SignIn returnUrl={`/show/${organizationId}/${productionId}`} />
          </>
        )}
        {latest.isError && !now && <LoadError message="No copy is saved on this device, and the server did not respond." onRetry={latest.refetch} />}
        {!now && !latest.isError && <p role="status">{saved.isPending ? 'Opening…' : 'Loading the show. The server may need a minute to wake up…'}</p>}
        <a href={leave} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
          Back to the cues
        </a>
      </main>
    )
  }

  const isBehind = now?.state === 'ready' && !isSame(now.show, shown)
  const isCurrent = isSame(shown, copy?.show)
  const isReady = !!copy && isCurrent && !!saved.data?.hasPage
  return (
    <ShowStage
      key={stage.revision}
      start={stage.start}
      onPlace={(index) => {
        place.current = index
      }}
      isMenuOpen={isMenuOpen}
      setIsMenuOpen={setIsMenuOpen}
      productionId={productionId}
      show={shown}
      leave={leave}
      status={isBehind ? 'Changed since' : isReady ? 'Ready offline' : 'Not saved'}
      isReady={isReady && !isBehind}
    >
      <div className="grid gap-2">
        {isReady && <p className="font-semibold text-tape-green">Ready offline. Saved {time.format(new Date(copy.savedAt))}.</p>}
        {copy && !isReady && <p>{isCurrent ? 'The copy on this device is not complete.' : 'The copy on this device is older than what you see.'} Save it again.</p>}
        {!copy && canSave() && <p>Without a network, this show does not open. Save it on this device first.</p>}
        {!canSave() && <p>This browser cannot keep a show for use without a network.</p>}
        {isBehind && <p className="font-semibold">The script or its cues have changed since. Nothing changes here until you ask for it.</p>}
        {now?.state === 'signedOut' && <p>You are signed out, so this cannot check for changes.</p>}
        {latest.isError && <p>The server did not respond, so this cannot check for changes.</p>}
        {(canSave() || isBehind) && (
          <button
            type="button"
            onClick={() => save.mutate()}
            disabled={save.isPending}
            className="min-h-11 justify-self-start rounded border border-ink-soft px-4 font-semibold disabled:opacity-60"
          >
            {save.isPending ? 'Saving…' : isBehind ? 'Get the changes' : copy ? 'Save again' : 'Save for offline'}
          </button>
        )}
        {save.isError && (
          <p role="alert" className="font-semibold text-danger">
            Not saved. {save.error.message}
          </p>
        )}
        {copy && <p className="text-sm text-ink-soft">Phones can clear saved shows after some days without use. Look for “Ready offline” on the day.</p>}
      </div>
    </ShowStage>
  )
}
