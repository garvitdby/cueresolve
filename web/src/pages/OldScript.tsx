import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useNavigate, useOutletContext, useParams } from 'react-router'
import { useCasting } from '../api/casting'
import { api } from '../api/client'
import { inShowOrder, type Cue } from '../api/cues'
import { failure } from '../api/organizations'
import { canManageScripts, formatPublished, reloadScript, speakersOf, splitSections, useScriptVersion, useVersionCues } from '../api/scripts'
import { Button } from '../components/Button'
import { ConfirmDialog } from '../components/ConfirmDialog'
import { CueItem } from '../components/CueItem'
import { LoadError } from '../components/LoadError'
import { ScriptText } from '../components/ScriptText'
import type { CurrentOrganization } from './Organization'

/** A version that was replaced, with the cues it had. Only for reading. */
export function OldScript() {
  const { id: organizationId, role, timeZone } = useOutletContext<CurrentOrganization>()
  const { productionId = '', versionId = '' } = useParams()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const script = useScriptVersion(organizationId, productionId, versionId)
  const cues = useVersionCues(organizationId, productionId, versionId)
  const casting = useCasting(organizationId, productionId)
  const [isRestoring, setIsRestoring] = useState(false)

  const restore = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.POST('/api/orgs/{organizationId}/productions/{productionId}/script/versions/{versionId}/restore', {
        params: { path: { organizationId, productionId, versionId } },
      })
      if (!response.ok) throw failure(error, 'This did not work. Please try again.')
    },
    onSuccess: async () => {
      await navigate(`/orgs/${organizationId}/productions/${productionId}/script`, { replace: true })
      await reloadScript(queryClient, organizationId, productionId)
    },
  })

  const back = (
    <Link
      to={`/orgs/${organizationId}/productions/${productionId}/script/versions`}
      className="inline-flex min-h-11 items-center text-cue underline underline-offset-4"
    >
      Back to all versions
    </Link>
  )
  if (!canManageScripts(role)) return <p>Only admins, production managers and stage managers can see older versions.</p>
  if ((script.isError && !script.data) || (cues.isError && !cues.data)) {
    return (
      <LoadError
        message="This version did not load."
        onRetry={() => {
          if (!script.data) void script.refetch()
          if (!cues.data) void cues.refetch()
        }}
      />
    )
  }
  if (script.data === undefined || cues.data === undefined) return <p role="status">Loading this version…</p>
  if (script.data === null || cues.data === null) return <p>This version was deleted. {back}</p>

  const { version, lines } = script.data
  const isOld = version.status === 'Replaced'
  const all = inShowOrder(cues.data, lines)
  const lost = all.filter(({ lostLine }) => lostLine)
  // Characters follow a speaker who is renamed, so they can have names this version does not know.
  const speakers = new Set(speakersOf(lines).map(({ name }) => name.toLowerCase()))
  const unknown = (casting.data?.characters ?? [])
    .filter(({ name, lines, people }) => lines > 0 && people.length > 0 && !speakers.has(name.toLowerCase()))
    .map(({ name }) => name)
  const byLine = new Map<string, Cue[]>()
  for (const cue of all) if (!cue.lostLine) byLine.set(cue.lineId, [...(byLine.get(cue.lineId) ?? []), cue])

  return (
    <section aria-labelledby="version">
      {back}
      <h2 id="version" className="mt-2 text-xl font-bold break-words">
        {isOld ? 'Older version' : 'Version'}: {version.name}
      </h2>
      {version.publishedAt && <p className="mt-1 text-ink-soft">Published {formatPublished(version.publishedAt, timeZone)}</p>}
      {isOld && (
        <Button look="secondary" className="mt-3" onClick={() => setIsRestoring(true)}>
          Go back to this version
        </Button>
      )}
      {lost.length > 0 && (
        <section aria-labelledby="lost" className="mt-6 max-w-prose">
          <h3 id="lost" className="font-bold">
            Cues that had no place
          </h3>
          <ul className="mt-2 grid gap-2">
            {lost.map((cue) => (
              <CueItem key={cue.id} cue={cue} />
            ))}
          </ul>
        </section>
      )}
      <div className="mt-6 grid max-w-prose gap-8">
        {splitSections(lines).map(({ id, title, lines }) => (
          <section key={id} aria-label={title} className="grid gap-1">
            {lines.map((line, index) => (
              <div key={line.id}>
                <ScriptText {...line} showsSpeaker={line.speaker !== lines[index - 1]?.speaker} />
                {byLine.has(line.id) && (
                  <ul className="my-2 grid gap-2">
                    {byLine.get(line.id)!.map((cue) => (
                      <CueItem key={cue.id} cue={cue} />
                    ))}
                  </ul>
                )}
              </div>
            ))}
          </section>
        ))}
      </div>

      {isRestoring && (
        <ConfirmDialog
          title="Go back to this version?"
          action="Go back"
          isPending={restore.isPending || casting.isPending}
          error={restore.error?.message}
          onConfirm={() => restore.mutate()}
          onClose={() => setIsRestoring(false)}
        >
          <p>Everyone reads it from then on, with the cues and silent characters it had.</p>
          {unknown.length > 0 && (
            <p className="mt-2 font-semibold">
              Nobody with these names speaks in this version: {unknown.join(', ')}. The people cast for them stay with these names. If a
              character was called something else then, rename it on the cast page afterwards.
            </p>
          )}
          <p className="mt-2">The script they read now is kept with its own cues, so you can go back to it too. Cues are not copied between the two.</p>
        </ConfirmDialog>
      )}
    </section>
  )
}
