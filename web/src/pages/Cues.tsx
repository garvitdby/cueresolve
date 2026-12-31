import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { Link, useOutletContext, useParams, useSearchParams } from 'react-router'
import { cueTypeNames, cueTypes, describePlace, inShowOrder, useCues, type Cue, type CueType } from '../api/cues'
import { canManageScripts, scriptKey, splitSections, useScript, type ScriptLine } from '../api/scripts'
import { Button } from '../components/Button'
import { CueForm } from '../components/CueForm'
import { Filter } from '../components/Filter'
import { LoadError } from '../components/LoadError'
import { NoProduction } from '../components/NoProduction'
import { ScriptText } from '../components/ScriptText'
import { useFocusAfterMove } from '../components/useFocusAfterMove'
import type { CurrentOrganization } from './Organization'

const link = 'inline-flex min-h-11 items-center text-cue underline underline-offset-4'
const action = 'min-h-11 min-w-11 shrink-0 font-semibold text-cue underline underline-offset-4'

/** Beside the script one scene at a time, so a long script stays quick, or as a list of the whole show. */
export function Cues() {
  const { id: organizationId, role } = useOutletContext<CurrentOrganization>()
  const { productionId = '' } = useParams()
  const queryClient = useQueryClient()
  const script = useScript(organizationId, productionId)
  const cues = useCues(organizationId, productionId)
  const [params, setParams] = useSearchParams()
  const [open, setOpen] = useState<{ lineId: string; cue?: Cue }>()
  const focusAfterMove = useFocusAfterMove(open)

  // The script is kept for some minutes, and someone may have split a line since. Its cues would then have no place here.
  const known = new Set(script.data?.lines.map(({ id }) => id))
  const isBehind = !!script.data && !!cues.data?.some(({ lineId }) => !known.has(lineId))
  useEffect(() => {
    if (isBehind) void queryClient.invalidateQueries({ queryKey: scriptKey(organizationId, productionId), exact: true })
  }, [isBehind, cues.dataUpdatedAt, queryClient, organizationId, productionId])

  if ((script.isError && !script.data) || (cues.isError && !cues.data)) {
    return (
      <LoadError
        message="The cues did not load."
        onRetry={() => {
          if (!script.data) void script.refetch()
          if (!cues.data) void cues.refetch()
        }}
      />
    )
  }
  if (script.data === null || cues.data === null) return <NoProduction organizationId={organizationId} />
  if (!script.data || !cues.data) return <p role="status">Loading cues…</p>

  const { version, lines } = script.data
  const canManage = canManageScripts(role)
  const sections = splitSections(lines)
  const all = inShowOrder(cues.data, lines)
  const isList = params.get('view') === 'list'
  // A link can name a scene or type that is gone. That must not hide everything.
  const type = cueTypes.find((option) => option === params.get('type'))
  const asked = sections.findIndex(({ id }) => id === params.get('scene'))
  // An act heading alone is no place to start.
  const first = Math.max(0, sections.findIndex((other) => other.lines.length > 1))
  const current = asked < 0 ? first : asked
  const section = sections[current]
  const setParam = (name: string, value: string) =>
    setParams(
      (previous) => {
        const next = new URLSearchParams(previous)
        if (value) next.set(name, value)
        else next.delete(name)
        return next
      },
      { replace: true },
    )
  const goTo = (index: number) => {
    setParam('scene', sections[index].id)
    document.getElementById('cues')?.scrollIntoView()
  }

  const shown = all.filter((cue) => !type || cue.type === type)
  const byLine = new Map<string, Cue[]>()
  for (const cue of shown) byLine.set(cue.lineId, [...(byLine.get(cue.lineId) ?? []), cue])
  const sceneOptions = sections.map(({ id, title }): [string, string] => [id, title.slice(0, 80)])
  const listed = sections
    .filter((_, index) => asked < 0 || index === asked)
    .map((other) => ({ ...other, cues: other.lines.flatMap(({ id }) => byLine.get(id) ?? []) }))
    .filter((other) => other.cues.length > 0)
  const lineOf = new Map(lines.map((line) => [line.id, line]))
  const edit = canManage ? (cue: Cue) => setOpen({ lineId: cue.lineId, cue }) : undefined

  return (
    <section aria-labelledby="cues">
      <div className="flex flex-wrap gap-x-6">
        <Link to={`/orgs/${organizationId}/productions/${productionId}`} className={link}>
          Back to the production
        </Link>
        <Link to={`/orgs/${organizationId}/productions/${productionId}/script`} className={link}>
          Read the script
        </Link>
      </div>
      <div className="mt-2 flex flex-wrap items-center justify-between gap-3">
        <h2 id="cues" tabIndex={-1} className="text-xl font-bold">
          Cues
        </h2>
        {section && (
          <div role="group" aria-label="View" className="flex">
            {[
              { label: 'With the script', value: '' },
              { label: 'List', value: 'list' },
            ].map(({ label, value }) => (
              <button
                key={label}
                type="button"
                aria-pressed={isList === (value === 'list')}
                onClick={() => setParam('view', value)}
                className="min-h-11 border border-ink-soft bg-sheet px-4 font-semibold first:rounded-l last:-ml-px last:rounded-r aria-pressed:bg-ink aria-pressed:text-white"
              >
                {label}
              </button>
            ))}
          </div>
        )}
      </div>

      {!section && (
        <p className="mt-3">
          {version ? 'The script has no lines.' : 'Cues hang on the lines of the script. They can be added once a script is published.'}
        </p>
      )}
      {section && (
        <>
          <div className="mt-4 grid grid-cols-2 gap-3 sm:max-w-xl">
            {isList ? (
              <Filter label="Scene" value={section && asked >= 0 ? section.id : ''} onChange={(value) => setParam('scene', value)} options={sceneOptions} />
            ) : (
              <label className="min-w-0 font-semibold">
                Scene
                <select value={section.id} onChange={(event) => setParam('scene', event.target.value)} className="field mt-1 w-full font-normal">
                  {sceneOptions.map(([id, title]) => (
                    <option key={id} value={id}>
                      {title}
                    </option>
                  ))}
                </select>
              </label>
            )}
            <Filter
              label="Type"
              value={type ?? ''}
              onChange={(value) => setParam('type', value)}
              options={cueTypes.map((option) => [option, cueTypeNames[option]])}
            />
          </div>

          {isList && listed.length === 0 && (
            <p className="mt-4">
              {all.length > 0
                ? 'No cue matches these filters.'
                : canManage
                  ? 'No cues yet. Add them in the view with the script.'
                  : 'No cues yet.'}
            </p>
          )}
          {isList &&
            listed.map(({ id, title, cues }) => (
              <section key={id} aria-labelledby={`scene-${id}`} className="mt-6 max-w-prose">
                <h3 id={`scene-${id}`} className="font-bold break-words">
                  {title}
                </h3>
                <ul className="mt-2 grid gap-2">
                  {cues.map((cue) => (
                    <CueItem key={cue.id} cue={cue} line={lineOf.get(cue.lineId)} onEdit={edit} />
                  ))}
                </ul>
              </section>
            ))}

          {!isList && (
            <>
              <ul className="mt-4 divide-y divide-line border-y border-line">
                {section.lines.map((line, index) => (
                  <li key={line.id} className="grid gap-x-6 gap-y-2 py-2 md:grid-cols-[minmax(0,1fr)_22rem]">
                    <div className="flex items-start justify-between gap-4">
                      <div className="min-w-0 max-w-prose flex-1 py-2">
                        <ScriptText {...line} showsSpeaker={line.speaker !== section.lines[index - 1]?.speaker} />
                      </div>
                      {canManage && (
                        <button
                          id={`add-${line.id}`}
                          type="button"
                          aria-label={`Add a cue to: ${line.text.slice(0, 60)}`}
                          onClick={() => setOpen({ lineId: line.id })}
                          className={action}
                        >
                          Add cue
                        </button>
                      )}
                    </div>
                    {byLine.has(line.id) && (
                      <ul className="grid content-start gap-2">
                        {byLine.get(line.id)!.map((cue) => (
                          <CueItem key={cue.id} cue={cue} onEdit={edit} />
                        ))}
                      </ul>
                    )}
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
        </>
      )}

      {open && (
        <CueForm
          organizationId={organizationId}
          productionId={productionId}
          sections={sections}
          cues={all}
          cue={open.cue}
          lineId={open.lineId}
          type={type}
          onClose={() => setOpen(undefined)}
          onDeleted={() => {
            focusAfterMove(isList ? 'cues' : `add-${open.lineId}`)
            setOpen(undefined)
          }}
        />
      )}
    </section>
  )
}

/** The name is always written too, so nothing depends on seeing the colour. */
const tapes: Record<CueType, string> = {
  Light: 'border-l-tape-yellow',
  Sound: 'border-l-tape-pink',
  Prop: 'border-l-tape-green',
  Entrance: 'border-l-cue',
  Exit: 'border-l-ink',
  Other: 'border-l-ink-soft',
}

interface CueItemProps {
  cue: Cue
  /** Left out where the cue stands beside its line. */
  line?: ScriptLine
  onEdit?: (cue: Cue) => void
}

function CueItem({ cue, line, onEdit }: CueItemProps) {
  const name = `${cueTypeNames[cue.type]} ${cue.number}`
  return (
    <li className={`flex items-start justify-between gap-3 rounded border border-l-8 border-line bg-sheet px-3 py-1 ${tapes[cue.type]}`}>
      <div className="min-w-0 py-2 break-words">
        <p>
          <span className="font-bold">{name}</span> <span className="text-ink-soft">{describePlace(cue)}</span>
        </p>
        {line && (
          <p className="text-ink-soft">
            {line.speaker && `${line.speaker}: `}
            {line.text.length > 120 ? `${line.text.slice(0, 120)}…` : line.text}
          </p>
        )}
        {cue.standbyNote && <p className="whitespace-pre-line">Standby: {cue.standbyNote}</p>}
        {cue.goNote && <p className="whitespace-pre-line">Go: {cue.goNote}</p>}
      </div>
      {onEdit && (
        <button type="button" aria-label={`Edit ${name}`} onClick={() => onEdit(cue)} className={action}>
          Edit
        </button>
      )}
    </li>
  )
}
