import { Link, useOutletContext, useParams } from 'react-router'
import { canManageScripts, formatPublished, useScriptVersions } from '../api/scripts'
import { LoadError } from '../components/LoadError'
import { NoProduction } from '../components/NoProduction'
import type { CurrentOrganization } from './Organization'

const link = 'inline-flex min-h-11 items-center text-cue underline underline-offset-4'

export function ScriptVersions() {
  const { id, role, timeZone } = useOutletContext<CurrentOrganization>()
  const { productionId = '' } = useParams()
  const { data, isError, refetch } = useScriptVersions(id, productionId)
  const script = `/orgs/${id}/productions/${productionId}/script`

  if (!canManageScripts(role)) return <p>Only admins, production managers and stage managers can see older versions.</p>
  if (isError && !data) return <LoadError message="The versions did not load." onRetry={refetch} />
  if (data === undefined) return <p role="status">Loading versions…</p>
  if (data === null) return <NoProduction organizationId={id} />

  return (
    <section aria-labelledby="versions" className="max-w-prose">
      <Link to={script} className={link}>
        Back to the script
      </Link>
      <h2 id="versions" className="mt-2 text-xl font-bold">
        Versions of the script
      </h2>
      <p className="mt-2">The last ten published versions are kept, each with the cues it had.</p>
      {data.length === 0 && <p className="mt-3">Nothing was published yet.</p>}
      {data.length > 0 && (
        <ul className="mt-4 divide-y divide-line border-y border-line">
          {data.map(({ id, name, status, publishedAt }) => (
            <li key={id} className="py-2">
              <Link to={status === 'Current' ? script : `${id}/read`} className={`${link} max-w-full`}>
                <span className="min-w-0 break-words">{name}</span>
              </Link>
              <p className="text-ink-soft">
                {status === 'Current' && <span className="font-semibold text-tape-green">Everyone reads this one. </span>}
                {publishedAt && `Published ${formatPublished(publishedAt, timeZone)}`}
              </p>
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
