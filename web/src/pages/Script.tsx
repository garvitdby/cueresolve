import { Link, useOutletContext, useParams, useSearchParams } from 'react-router'
import { canManageScripts, onlySpeaker, speakersOf, splitSections, useScript } from '../api/scripts'
import { Filter } from '../components/Filter'
import { LoadError } from '../components/LoadError'
import { NoProduction } from '../components/NoProduction'
import { ScriptText } from '../components/ScriptText'
import type { CurrentOrganization } from './Organization'

const link = 'inline-flex min-h-11 items-center text-cue underline underline-offset-4'

export function Script() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  const { productionId = '' } = useParams()
  const { data, isError, refetch } = useScript(id, productionId)
  const [params, setParams] = useSearchParams()

  if (isError && !data) return <LoadError message="The script did not load." onRetry={refetch} />
  if (data === undefined) return <p role="status">Loading script…</p>
  if (data === null) return <NoProduction organizationId={id} />

  const { version, lines, draft } = data
  const canManage = canManageScripts(role)
  const speakers = speakersOf(lines)
  // A link can name someone who no longer speaks. That must not hide the whole script.
  const asked = params.get('speaker') ?? ''
  const speaker = speakers.some(({ name }) => name === asked) ? asked : ''
  const all = splitSections(lines)
  const sections = speaker ? onlySpeaker(all, speaker) : all

  return (
    <section aria-labelledby="script">
      <Link to={`/orgs/${id}/productions/${productionId}`} className={link}>
        Back to the production
      </Link>
      <h2 id="script" className="mt-2 text-xl font-bold">
        Script
      </h2>
      {canManage && (
        <div className="flex flex-wrap gap-x-6">
          {draft ? (
            <Link to={`versions/${draft.id}`} className={link}>
              Continue with the draft “{draft.name}”
            </Link>
          ) : (
            <Link to="import" className={link}>
              {version ? 'Import a new version' : 'Import a script'}
            </Link>
          )}
          {version && (
            <Link to={`versions/${version.id}`} className={link}>
              Correct this script
            </Link>
          )}
          {version && (
            <Link to="versions" className={link}>
              See all versions
            </Link>
          )}
        </div>
      )}
      {!version && (
        <p className="mt-3">
          {draft ? 'Nobody else sees the draft until you publish it.' : canManage ? 'There is no script yet.' : 'There is no script yet. It appears here when it is ready.'}
        </p>
      )}
      {version && (
        <>
          <div className="sticky top-0 z-10 -mx-1 mt-3 grid grid-cols-2 gap-3 border-b border-line bg-floor px-1 py-3">
            <label className="min-w-0 font-semibold">
              Go to
              <select
                value=""
                onChange={(event) => {
                  const section = document.getElementById(`section-${event.target.value}`)
                  section?.scrollIntoView()
                  section?.focus({ preventScroll: true })
                }}
                className="field mt-1 w-full font-normal"
              >
                <option value="">Choose a scene</option>
                {sections.map(({ id, title }) => (
                  <option key={id} value={id}>
                    {title.slice(0, 80)}
                  </option>
                ))}
              </select>
            </label>
            <Filter
              label="Only the lines of"
              value={speaker}
              onChange={(value) => setParams(value ? { speaker: value } : {}, { replace: true })}
              options={speakers.map(({ name, lines }) => [name, `${name} (${lines})`])}
            />
          </div>
          <div className="mt-4 grid max-w-prose gap-8">
            {sections.map(({ id, title, lines }) => (
              <section
                key={id}
                id={`section-${id}`}
                tabIndex={-1}
                aria-label={title}
                className="grid scroll-mt-28 gap-1"
              >
                {lines.map((line, index) => (
                  <ScriptText key={line.id} {...line} showsSpeaker={line.speaker !== lines[index - 1]?.speaker} />
                ))}
              </section>
            ))}
          </div>
        </>
      )}
    </section>
  )
}
