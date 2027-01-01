import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useOutletContext, useParams } from 'react-router'
import { api } from '../api/client'
import { cueTypeNames } from '../api/cues'
import { failure } from '../api/organizations'
import { canManageScripts, formatPublished, lineKindNames, reloadScript, useComparison, type ScriptChange } from '../api/scripts'
import { Button } from '../components/Button'
import { LoadError } from '../components/LoadError'
import type { CurrentOrganization } from './Organization'

const count = (number: number, one: string, many: string) => `${number} ${number === 1 ? one : many}`

/** What a draft changes, before everyone reads it. */
export function PublishScript() {
  const { id: organizationId, role, timeZone } = useOutletContext<CurrentOrganization>()
  const { productionId = '', versionId = '' } = useParams()
  const queryClient = useQueryClient()
  const navigate = useNavigate()

  const script = `/orgs/${organizationId}/productions/${productionId}/script`
  const publish = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.POST('/api/orgs/{organizationId}/productions/{productionId}/script/versions/{versionId}/publish', {
        params: { path: { organizationId, productionId, versionId }, query: { reviewed: data?.state ?? undefined } },
      })
      if (!response.ok) throw failure(error, 'This did not work. Please try again.')
    },
    // It may be refused because something changed, which is then shown.
    onError: () => refetch(),
    onSuccess: async () => {
      // Cues without a place are the next thing to do.
      await navigate(data?.lostCues.length ? `/orgs/${organizationId}/productions/${productionId}/cues` : script, { replace: true })
      await reloadScript(queryClient, organizationId, productionId)
    },
  })

  // Once it is published there is no draft to compare, and asking again would say so for a moment.
  const { data, isError, isFetching, refetch } = useComparison(organizationId, productionId, versionId, publish.isIdle || publish.isError)

  const back = (
    <Link to=".." relative="path" className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
      Back to the draft
    </Link>
  )
  if (!canManageScripts(role)) return <p>Only admins, production managers and stage managers can publish scripts.</p>
  if (isError && !data) return <LoadError message="The comparison did not load." onRetry={refetch} />
  if (data === undefined) return <p role="status">Comparing with the published script…</p>
  if (data === null) {
    return (
      <p>
        This draft was already published or deleted.{' '}
        <Link to={script} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
          Back to the script
        </Link>
      </p>
    )
  }

  const { current, added, changed, removed, changes, cues, lostCues, deleted } = data
  const total = added + changed + removed
  return (
    <section aria-labelledby="publish" className="max-w-prose">
      {back}
      <h2 id="publish" className="mt-2 text-xl font-bold">
        Publish this script?
      </h2>
      <p className="mt-2">Every member of your organization can read it from then on. You can still correct lines afterwards.</p>
      {current && (
        <>
          <p className="mt-2 break-words">
            It takes the place of “{current.name}”, which you can still read and go back to. Who plays whom stays. Silent characters stay in
            the scenes that are found again.
          </p>
          {deleted && (
            <p className="mt-2 font-semibold break-words">
              Ten published versions are kept. The oldest, “{deleted.name}”
              {deleted.publishedAt && ` from ${formatPublished(deleted.publishedAt, timeZone)}`}, will be deleted with its cues.
            </p>
          )}
        </>
      )}
      {publish.isError && (
        <p role="alert" className="mt-3 font-semibold text-danger">
          {publish.error.message}
        </p>
      )}
      <Button className="mt-4" onClick={() => publish.mutate()} disabled={publish.isPending || isFetching}>
        Publish
      </Button>

      {current && cues > 0 && (
        <section aria-labelledby="cues" className="mt-8">
          <h3 id="cues" className="text-lg font-bold">
            Cues
          </h3>
          <p className="mt-1">
            {lostCues.length === 0
              ? cues === 1
                ? 'The cue keeps its place.'
                : `All ${cues} cues keep their place.`
              : `${cues - lostCues.length} of ${count(cues, 'cue', 'cues')} keep their place. The others are not lost: you give them a new place after publishing.`}
          </p>
          {lostCues.length > 0 && (
            <ul className="mt-2 divide-y divide-line border-y border-line">
              {lostCues.map(({ type, number, line }) => (
                <li key={`${type} ${number}`} className="py-2 break-words">
                  <span className="font-bold">
                    {cueTypeNames[type]} {number}
                  </span>{' '}
                  <span className="text-ink-soft">was at: {line}</span>
                </li>
              ))}
            </ul>
          )}
        </section>
      )}

      {current && (
        <section aria-labelledby="changes" className="mt-8">
          <h3 id="changes" className="text-lg font-bold">
            Changes
          </h3>
          <p className="mt-1">
            {total === 0
              ? 'The lines are the same as in the published script.'
              : `${count(added, 'line', 'lines')} added, ${changed} changed, ${removed} removed.`}
            {total > changes.length && ` Only the first ${changes.length} are shown.`}
          </p>
          {total > 0 && (
            <ul className="mt-2 divide-y divide-line border-y border-line">
              {changes.map((change, index) => (
                <Change key={index} {...change} />
              ))}
            </ul>
          )}
        </section>
      )}
    </section>
  )
}

function Change({ before, after, cues }: ScriptChange) {
  // Said when it is the only difference, or the two lines would look the same.
  const isKindShown = before && after && before.kind !== after.kind
  const describe = ({ kind, speaker, text }: NonNullable<ScriptChange['before']>) =>
    `${isKindShown ? `${lineKindNames[kind]}: ` : ''}${speaker ? `${speaker}: ` : ''}${text}`
  return (
    <li className="py-2 break-words">
      <p className="text-sm font-semibold text-ink-soft">{before ? (after ? 'Changed' : 'Removed') : 'Added'}</p>
      {before && (
        <p className="text-ink-soft">
          <del>{describe(before)}</del>
        </p>
      )}
      {after && (
        <p>
          <ins className="no-underline">{describe(after)}</ins>
        </p>
      )}
      {cues.length > 0 && (
        <p className="text-sm text-ink-soft">
          Stays here: {cues.map(({ type, number }) => `${cueTypeNames[type]} ${number}`).join(', ')}
        </p>
      )}
    </li>
  )
}
