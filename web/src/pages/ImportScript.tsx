import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useNavigate, useOutletContext, useParams } from 'react-router'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { readScriptFile } from '../api/readScriptFile'
import { canManageScripts, scriptKey } from '../api/scripts'
import { Button } from '../components/Button'
import { ScriptText } from '../components/ScriptText'
import type { CurrentOrganization } from './Organization'

const plural = (count: number, one: string, more = `${one}s`) => `${count} ${count === 1 ? one : more}`

export function ImportScript() {
  const { id: organizationId, role } = useOutletContext<CurrentOrganization>()
  const { productionId = '' } = useParams()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const params = { path: { organizationId, productionId } }
  const [pasted, setPasted] = useState('')
  const [notNames, setNotNames] = useState<string[]>([])
  const [renames, setRenames] = useState<Record<string, string>>({})

  const preview = useMutation({
    mutationFn: async (source: File | string) => {
      const [name, text] = typeof source === 'string' ? ['Pasted text', source] : [source.name.slice(-200), await readScriptFile(source)]
      const { data, error } = await api.POST('/api/orgs/{organizationId}/productions/{productionId}/script/preview', {
        params,
        body: { name, text, notNames: [], renames: [] },
      })
      if (!data) throw failure(error, 'The script could not be read. Please try again.')
      return { name, text, ...data }
    },
    onMutate: () => {
      setNotNames([])
      setRenames({})
      save.reset()
    },
  })
  const save = useMutation({
    mutationFn: async ({ name, text }: { name: string; text: string }) => {
      const { data, error } = await api.POST('/api/orgs/{organizationId}/productions/{productionId}/script/versions', {
        params,
        body: {
          name,
          text,
          notNames,
          renames: Object.entries(renames)
            .filter(([from, to]) => from !== to && !notNames.includes(from))
            .map(([from, to]) => ({ from, to })),
        },
      })
      if (!data) throw failure(error, 'The script was not imported. Please try again.')
      return data.versionId
    },
    onSuccess: async (versionId) => {
      await queryClient.invalidateQueries({ queryKey: scriptKey(organizationId, productionId) })
      await navigate(`../versions/${versionId}`, { relative: 'path', replace: true })
    },
  })

  const back = (
    <Link to=".." relative="path" className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
      Back to the script
    </Link>
  )
  if (!canManageScripts(role)) return <p>Only admins, production managers and stage managers can import scripts. {back}</p>

  const found = preview.data
  const isBusy = preview.isPending || save.isPending
  return (
    <section aria-labelledby="import">
      {back}
      <h2 id="import" className="mt-2 text-xl font-bold">
        Import a script
      </h2>
      <p className="mt-2 max-w-prose">
        Final Draft (.fdx), Fountain and plain text files can be read, in English, Hindi or both. For Word or PDF, copy the text and
        paste it below. You can correct everything before anyone else sees it.
      </p>
      <label className="mt-5 block font-semibold">
        Script file
        <input
          type="file"
          accept=".fdx,.fountain,.txt,text/plain"
          disabled={isBusy}
          onChange={(event) => {
            const chosen = event.target.files?.[0]
            // Cleared so that choosing the same file again, after correcting it, still counts as a change.
            event.target.value = ''
            if (chosen) preview.mutate(chosen)
          }}
          className="mt-1 block w-full font-normal file:mr-4 file:min-h-11 file:rounded file:border file:border-ink-soft file:bg-sheet file:px-4 file:font-semibold"
        />
      </label>
      <form
        className="mt-5"
        onSubmit={(event) => {
          event.preventDefault()
          preview.mutate(pasted)
        }}
      >
        <label className="font-semibold">
          Or paste the text
          <textarea
            value={pasted}
            onChange={(event) => setPasted(event.target.value)}
            required
            maxLength={2_000_000}
            rows={6}
            spellCheck={false}
            className="field mt-1 w-full py-2 font-normal"
          />
        </label>
        <Button type="submit" look="secondary" disabled={isBusy} className="mt-2">
          Read this text
        </Button>
      </form>
      {preview.isPending && (
        <p role="status" className="mt-4">
          Reading the script…
        </p>
      )}
      {preview.isError && (
        <p role="alert" className="mt-4 font-semibold text-danger">
          {preview.error.message}
        </p>
      )}

      {found && !preview.isPending && (
        <div className="mt-8">
          <h3 className="text-lg font-bold break-words">{found.name}</h3>
          <p role="status">
            {[plural(found.acts, 'act'), plural(found.scenes, 'scene'), plural(found.speakers.length, 'speaker'), plural(found.lines, 'line')].join(', ')}.
          </p>
          {found.hasOldHindiFont && (
            <p role="alert" className="mt-3 border-l-8 border-tape-yellow pl-4">
              This looks typed in an old Hindi font such as Kruti Dev, which other programs cannot read. Convert it to Unicode first,
              then import it again.
            </p>
          )}
          {found.speakers.length > 0 ? (
            <fieldset className="mt-6">
              <legend className="text-lg font-bold">Who speaks</legend>
              <p className="max-w-prose">
                Untick what is not a character. If one character is spelled in several ways, give them all the same name.
              </p>
              <ul className="mt-2 divide-y divide-line border-y border-line">
                {found.speakers.map(({ name, lines }) => {
                  const isName = !notNames.includes(name)
                  return (
                    <li key={name} className="flex flex-wrap items-center gap-x-4 gap-y-1 py-2">
                      <label className="flex min-h-11 min-w-0 flex-1 basis-48 items-center gap-3">
                        <input
                          type="checkbox"
                          checked={isName}
                          onChange={() => setNotNames(isName ? [...notNames, name] : notNames.filter((other) => other !== name))}
                          className="size-5 shrink-0 accent-cue"
                        />
                        <span className="min-w-0 break-words">
                          {name} <span className="text-ink-soft">({plural(lines, 'line')})</span>
                        </span>
                      </label>
                      {isName && (
                        <input
                          aria-label={`Name for ${name}`}
                          value={renames[name] ?? name}
                          onChange={(event) => setRenames({ ...renames, [name]: event.target.value })}
                          maxLength={60}
                          autoComplete="off"
                          className="field min-w-0 flex-1 basis-40"
                        />
                      )}
                    </li>
                  )
                })}
              </ul>
            </fieldset>
          ) : (
            <p className="mt-4 max-w-prose">
              No speakers were found. Names are recognized before a colon, as in “Ram: Come.”, or on a line of their own above the speech.
            </p>
          )}
          <div className="mt-6">
            <Button onClick={() => save.mutate(found)} disabled={isBusy}>
              Save as a draft
            </Button>
            {save.isError && (
              <p role="alert" className="mt-3 font-semibold text-danger">
                {save.error.message}
              </p>
            )}
          </div>
          <h3 className="mt-8 text-lg font-bold">How it starts</h3>
          <div className="mt-2 grid max-w-prose gap-1 border-l-2 border-line pl-4">
            {found.start.map((line, index) => (
              <ScriptText key={index} {...line} showsSpeaker={line.speaker !== found.start[index - 1]?.speaker} />
            ))}
          </div>
        </div>
      )}
    </section>
  )
}
