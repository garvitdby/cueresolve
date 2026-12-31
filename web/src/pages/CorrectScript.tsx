import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useNavigate, useOutletContext, useParams } from 'react-router'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { canManageScripts, lineKindNames, scriptKey, speakersOf, splitSections, useScriptVersion, type ScriptLine } from '../api/scripts'
import { Button } from '../components/Button'
import { ConfirmDialog } from '../components/ConfirmDialog'
import { LoadError } from '../components/LoadError'
import { RenameSpeaker } from '../components/RenameSpeaker'
import { ScriptLineForm } from '../components/ScriptLineForm'
import { ScriptText } from '../components/ScriptText'
import { useFocusAfterMove } from '../components/useFocusAfterMove'
import type { CurrentOrganization } from './Organization'

type Open = 'publish' | 'delete' | 'rename' | { line: ScriptLine; isNew: boolean }

/** One scene at a time, so a long script stays quick to work on. */
export function CorrectScript() {
  const { id: organizationId, role } = useOutletContext<CurrentOrganization>()
  const { productionId = '', versionId = '' } = useParams()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const { data, isError, refetch } = useScriptVersion(organizationId, productionId, versionId)
  const [place, setPlace] = useState('')
  const [open, setOpen] = useState<Open>()
  const focusAfterMove = useFocusAfterMove(open)
  const close = () => setOpen(undefined)

  const script = `/orgs/${organizationId}/productions/${productionId}/script`
  const params = { path: { organizationId, productionId, versionId } }
  const finish = useMutation({
    mutationFn: async (action: 'publish' | 'delete') => {
      const { response, error } =
        action === 'publish'
          ? await api.POST('/api/orgs/{organizationId}/productions/{productionId}/script/versions/{versionId}/publish', { params })
          : await api.DELETE('/api/orgs/{organizationId}/productions/{productionId}/script/versions/{versionId}', { params })
      if (response.status === 404) throw new Error('This draft was already published or deleted.')
      if (!response.ok) throw failure(error, 'This did not work. Please try again.')
    },
    onSuccess: async () => {
      await navigate(script, { replace: true })
      await queryClient.invalidateQueries({ queryKey: scriptKey(organizationId, productionId) })
    },
  })

  const back = (
    <Link to={script} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
      Back to the script
    </Link>
  )
  if (!canManageScripts(role)) return <p>Only admins, production managers and stage managers can correct scripts. {back}</p>
  if (isError && !data) return <LoadError message="The script did not load." onRetry={refetch} />
  if (data === undefined) return <p role="status">Loading script…</p>
  if (data === null) return <p>This version was replaced or deleted. {back}</p>

  const { version, lines } = data
  const isDraft = version.status === 'Draft'
  const sections = splitSections(lines)
  // A heading that became a direction no longer starts a section, but the line is still in one.
  const current = Math.max(0, sections.findIndex((section) => section.lines.some(({ id }) => id === place)))
  const section = sections[current]
  const speakers = speakersOf(lines).map(({ name }) => name)
  /** A corrected heading can move its line to another section. This follows the line. */
  const stayAt = (lineId: string) => {
    setPlace(lineId)
    focusAfterMove(`edit-${lineId}`)
  }
  const goTo = (index: number) => {
    setPlace(sections[index].id)
    document.getElementById('scene')?.scrollIntoView()
  }

  return (
    <section aria-labelledby="correct">
      {back}
      <h2 id="correct" className="mt-2 text-xl font-bold break-words">
        {isDraft ? 'Draft' : 'Correct the script'}: {version.name}
      </h2>
      <p className="mt-2 max-w-prose">
        {isDraft
          ? 'Only people who manage scripts see this draft. Every correction is saved at once, so you can stop and go on later.'
          : 'Everyone reads this script. Each correction is visible to them at once.'}
      </p>
      <div className="mt-4 flex flex-wrap gap-3">
        {isDraft && (
          <Button onClick={() => setOpen('publish')} disabled={lines.length === 0}>
            Publish
          </Button>
        )}
        {speakers.length > 0 && (
          <Button look="secondary" onClick={() => setOpen('rename')}>
            Rename a speaker
          </Button>
        )}
        {isDraft && (
          <Button look="secondary" onClick={() => setOpen('delete')}>
            Delete draft
          </Button>
        )}
      </div>

      {!section && <p className="mt-6">There are no lines left.</p>}
      {section && (
        <>
          <label id="scene" className="mt-6 block max-w-prose scroll-mt-4 font-semibold">
            Scene
            <select
              value={section.id}
              onChange={(event) => setPlace(event.target.value)}
              className="field mt-1 w-full font-normal"
            >
              {sections.map(({ id, title, lines }) => (
                <option key={id} value={id}>
                  {title.slice(0, 80)} ({lines.length})
                </option>
              ))}
            </select>
          </label>
          <ul className="mt-4 max-w-prose divide-y divide-line border-y border-line">
            {section.lines.map((line, index) => (
              <li key={line.id} className="flex items-start justify-between gap-4 py-1">
                <div className="min-w-0 flex-1 py-2">
                  {/* Said for headings too, because a wrong one is easy to miss. */}
                  {line.kind !== 'Speech' && <p className="text-sm text-ink-soft">{lineKindNames[line.kind]}</p>}
                  <ScriptText {...line} showsSpeaker={line.speaker !== section.lines[index - 1]?.speaker} />
                </div>
                <button
                  id={`edit-${line.id}`}
                  type="button"
                  aria-label={`Correct: ${line.text.slice(0, 60)}`}
                  onClick={() => setOpen({ line, isNew: false })}
                  className="min-h-11 min-w-11 shrink-0 font-semibold text-cue underline underline-offset-4"
                >
                  Edit
                </button>
              </li>
            ))}
          </ul>
          <div className="mt-4 flex flex-wrap gap-3">
            {current > 0 && (
              <Button look="secondary" onClick={() => goTo(current - 1)}>
                Previous scene
              </Button>
            )}
            {current < sections.length - 1 && (
              <Button look="secondary" onClick={() => goTo(current + 1)}>
                Next scene
              </Button>
            )}
          </div>
        </>
      )}

      {open === 'publish' && (
        <ConfirmDialog
          title="Publish this script?"
          action="Publish"
          isPending={finish.isPending}
          error={finish.error?.message}
          onConfirm={() => finish.mutate('publish')}
          onClose={close}
        >
          <p>Every member of your organization can read it from now on. It takes the place of the script they see now, if there is one.</p>
          <p className="mt-2">
            You can still correct lines afterwards. Who plays whom stays. Silent characters stay in the scenes whose headings are the same.
          </p>
        </ConfirmDialog>
      )}
      {open === 'delete' && (
        <ConfirmDialog
          title="Delete this draft?"
          action="Delete"
          isDanger
          isPending={finish.isPending}
          error={finish.error?.message}
          onConfirm={() => finish.mutate('delete')}
          onClose={close}
        >
          <p>The draft and all corrections made in it are lost. A published script stays as it is.</p>
        </ConfirmDialog>
      )}
      {open === 'rename' && (
        <RenameSpeaker organizationId={organizationId} productionId={productionId} versionId={versionId} speakers={speakers} onClose={close} />
      )}
      {typeof open === 'object' && (
        <ScriptLineForm
          key={`${open.line.id} ${open.isNew}`}
          organizationId={organizationId}
          productionId={productionId}
          versionId={versionId}
          line={open.line}
          isNew={open.isNew}
          next={lines[lines.findIndex(({ id }) => id === open.line.id) + 1]}
          speakers={speakers}
          onAddAfter={() => setOpen({ line: open.line, isNew: true })}
          onDeleted={() => {
            const place = section.lines.findIndex(({ id }) => id === open.line.id)
            const neighbour = section.lines[place + 1] ?? section.lines[place - 1]
            if (neighbour) stayAt(neighbour.id)
            close()
          }}
          onClose={() => {
            stayAt(open.line.id)
            close()
          }}
        />
      )}
    </section>
  )
}
