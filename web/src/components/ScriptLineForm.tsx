import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useId, useState } from 'react'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { lineKindNames, lineKinds, saveEdit, versionKey, type ScriptEdit, type ScriptLine, type ScriptLineKind } from '../api/scripts'
import { Button } from './Button'
import { Dialog } from './Dialog'

interface Props {
  organizationId: string
  productionId: string
  versionId: string
  /** The line to change, or the one a new line goes after. */
  line: ScriptLine
  isNew: boolean
  next: ScriptLine | undefined
  speakers: string[]
  onAddAfter: () => void
  onDeleted: () => void
  onClose: () => void
}

export function ScriptLineForm({ organizationId, productionId, versionId, line, isNew, next, speakers, onAddAfter, onDeleted, onClose }: Props) {
  const queryClient = useQueryClient()
  const listId = useId()
  const [kind, setKind] = useState<ScriptLineKind>(isNew ? 'Speech' : line.kind)
  const [speaker, setSpeaker] = useState(line.speaker ?? '')
  const [text, setText] = useState(isNew ? '' : line.text)
  const path = { organizationId, productionId, versionId }
  const linePath = { ...path, lineId: line.id }

  const save = useMutation({
    mutationFn: async (action: 'save' | 'join' | 'delete') => {
      const to = { kind, text, speaker: kind === 'Speech' ? speaker : null }
      const { data, error } =
        action === 'join'
          ? await api.POST('/api/orgs/{organizationId}/productions/{productionId}/script/versions/{versionId}/lines/{lineId}/join', {
              params: { path: linePath },
            })
          : action === 'delete'
            ? await api.DELETE('/api/orgs/{organizationId}/productions/{productionId}/script/versions/{versionId}/lines/{lineId}', {
                params: { path: linePath },
              })
            : isNew
              ? await api.POST('/api/orgs/{organizationId}/productions/{productionId}/script/versions/{versionId}/lines', {
                  params: { path },
                  body: { afterId: line.id, line: to },
                })
              : await api.PUT('/api/orgs/{organizationId}/productions/{productionId}/script/versions/{versionId}/lines/{lineId}', {
                  params: { path: linePath },
                  // Only what differs is changed, so this cannot undo what someone else changed meanwhile.
                  body: { from: { kind: line.kind, text: line.text, speaker: line.speaker }, to },
                })
      if (!data) throw failure(error, 'This was not saved. Please try again.')
      return data as ScriptEdit
    },
    onSuccess: async (edit, action) => {
      await saveEdit(queryClient, organizationId, productionId, versionId, edit)
      if (action === 'delete') onDeleted()
      else onClose()
    },
  })
  // Closing while it is being saved would let the answer close the next form.
  const close = () => {
    if (save.isPending) return
    // What is shown may be out of date, which is often why it failed.
    if (save.isError) void queryClient.invalidateQueries({ queryKey: versionKey(organizationId, productionId, versionId) })
    onClose()
  }
  const canJoin = next?.kind === line.kind && next.speaker === line.speaker
  const isUnchanged = !isNew && kind === line.kind && text === line.text && speaker === (line.speaker ?? '')

  return (
    <Dialog title={isNew ? 'Add a line' : 'Correct this line'} onClose={close}>
      <form
        className="mt-4 grid gap-4"
        onSubmit={(event) => {
          event.preventDefault()
          if (isUnchanged) close()
          else save.mutate('save')
        }}
      >
        <label className="font-semibold">
          This is a
          <select
            value={kind}
            onChange={(event) => setKind(event.target.value as ScriptLineKind)}
            className="field mt-1 w-full font-normal"
          >
            {lineKinds.map((option) => (
              <option key={option} value={option}>
                {lineKindNames[option]}
              </option>
            ))}
          </select>
        </label>
        {kind === 'Speech' && (
          <label className="font-semibold">
            Speaker
            <input
              value={speaker}
              onChange={(event) => setSpeaker(event.target.value)}
              required
              maxLength={60}
              list={listId}
              autoComplete="off"
              className="field mt-1 w-full font-normal"
            />
            <datalist id={listId}>
              {speakers.map((name) => (
                <option key={name} value={name} />
              ))}
            </datalist>
          </label>
        )}
        <div>
          <label className="font-semibold">
            Text
            <textarea
              value={text}
              onChange={(event) => setText(event.target.value)}
              required
              maxLength={20_000}
              rows={5}
              className="field mt-1 w-full py-2 font-normal"
            />
          </label>
          <p className="text-ink-soft">Press Enter inside the text to split it into several lines.</p>
        </div>
        {save.isError && (
          <p role="alert" className="font-semibold break-words text-danger">
            {save.error.message}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button look="secondary" onClick={close} disabled={save.isPending}>
            Cancel
          </Button>
          <Button type="submit" disabled={save.isPending}>
            Save
          </Button>
        </div>
      </form>
      {!isNew && (
        <div className="mt-5 flex flex-wrap gap-x-5 border-t border-line pt-3 *:min-h-11 *:font-semibold *:underline *:underline-offset-4">
          <button type="button" onClick={onAddAfter} disabled={save.isPending} className="text-cue">
            Add a line after this
          </button>
          {/* These use the saved line, so typing would be lost. */}
          {isUnchanged && canJoin && (
            <button type="button" onClick={() => save.mutate('join')} disabled={save.isPending} className="text-cue">
              Join with the next line
            </button>
          )}
          {isUnchanged && (
            <button type="button" onClick={() => save.mutate('delete')} disabled={save.isPending} className="text-danger">
              Delete line
            </button>
          )}
        </div>
      )}
    </Dialog>
  )
}
