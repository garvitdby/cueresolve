import { useState } from 'react'
import { api } from '../api/client'
import { cueTypeNames, cueTypes, cuesKey, hasWord, suggestNumber, type Cue, type CuePlace, type CueType } from '../api/cues'
import { scriptKey, type ScriptSection } from '../api/scripts'
import { ConfirmDialog } from './ConfirmDialog'
import { SavingForm } from './SavingForm'
import { useSave } from './useSave'

interface Props {
  organizationId: string
  productionId: string
  sections: ScriptSection[]
  /** In show order. */
  cues: Cue[]
  /** As it was when the form was opened. Left out when adding one. */
  cue?: Cue
  /** Where a new one goes, as far as the page can tell. */
  lineId: string
  type?: CueType
  onClose: () => void
  onDeleted: () => void
}

const field = 'field mt-1 w-full font-normal'

export function CueForm({ organizationId, productionId, sections, cues, cue: given, lineId: suggested, type: usual, onClose, onDeleted }: Props) {
  // As the form was opened. Loading the cues again meanwhile must not change what counts as a change.
  const [cue] = useState(given)
  const [type, setType] = useState<CueType>(cue?.type ?? usual ?? 'Light')
  const [lineId, setLineId] = useState(cue?.lineId ?? suggested)
  const [place, setPlace] = useState<CuePlace>(cue?.place ?? 'Before')
  const [word, setWord] = useState(cue?.word ?? '')
  const [typed, setTyped] = useState(cue && String(cue.number))
  const [standbyNote, setStandbyNote] = useState(cue?.standbyNote ?? '')
  const [goNote, setGoNote] = useState(cue?.goNote ?? '')
  const [isDeleting, setIsDeleting] = useState(false)

  const lines = sections.flatMap((section) => section.lines)
  // Follows the type and place until the person enters their own.
  const number = typed ?? String(suggestNumber(cues, lines, { type, lineId, place, word }))
  const section = sections.find((other) => other.lines.some(({ id }) => id === lineId)) ?? sections[0]
  const text = lines.find(({ id }) => id === lineId)?.text ?? ''
  // Giving it a place ends the warning, so the word must not be wrong then.
  const isWordGone = !!cue?.lostLine && !!word.trim() && !hasWord(text, word)
  const key = cuesKey(organizationId, productionId)
  const path = { organizationId, productionId }

  const save = useSave(key, onClose, () => {
    const body = { lineId, type, number: Number(number), place, word: word || null, standbyNote: standbyNote || null, goNote: goNote || null }
    return cue
      ? api.PUT('/api/orgs/{organizationId}/productions/{productionId}/cues/{cueId}', {
          params: { path: { ...path, cueId: cue.id } },
          // Only what differs is changed, so this cannot undo what someone else changed meanwhile.
          body: { from: cue, to: body, givesPlace: !!cue.lostLine },
        })
      : api.POST('/api/orgs/{organizationId}/productions/{productionId}/cues', { params: { path }, body })
  }, scriptKey(organizationId, productionId))
  const remove = useSave(key, onDeleted, () =>
    api.DELETE('/api/orgs/{organizationId}/productions/{productionId}/cues/{cueId}', { params: { path: { ...path, cueId: cue!.id } } }),
  )

  if (cue && isDeleting) {
    return (
      <ConfirmDialog
        title={`Delete ${cueTypeNames[cue.type].toLowerCase()} cue ${cue.number}?`}
        action="Delete"
        isDanger
        isPending={remove.isPending}
        error={remove.error?.message}
        onConfirm={() => remove.mutate()}
        onClose={remove.close}
      >
        <p>This cannot be undone. The other cues keep their numbers.</p>
      </ConfirmDialog>
    )
  }

  return (
    <SavingForm
      title={cue ? `${cue.lostLine ? 'Give a place to' : 'Edit'} ${cueTypeNames[cue.type].toLowerCase()} cue ${cue.number}` : 'Add a cue'}
      save={save}
      canSave={!isWordGone}
      footer={
        cue && (
          <div className="mt-5 border-t border-line pt-3">
            <button
              type="button"
              disabled={save.isPending}
              onClick={() => setIsDeleting(true)}
              className="min-h-11 font-semibold text-danger underline underline-offset-4"
            >
              Delete cue
            </button>
          </div>
        )
      }
    >
      {cue?.lostLine && (
        <p className="break-words">
          It was at “{cue.lostLine}”, which is gone or has changed. The line chosen below is the closest one. Check it, then save.
        </p>
      )}
      <div className="grid grid-cols-2 gap-3">
        <label className="font-semibold">
          Type
          <select value={type} onChange={(event) => setType(event.target.value as CueType)} className={field}>
            {cueTypes.map((option) => (
              <option key={option} value={option}>
                {cueTypeNames[option]}
              </option>
            ))}
          </select>
        </label>
        <label className="font-semibold">
          Number
          <input
            type="number"
            value={number}
            onChange={(event) => setTyped(event.target.value)}
            required
            min={0.01}
            max={9999.99}
            step={0.01}
            className={field}
          />
        </label>
      </div>
      <label className="font-semibold">
        Scene
        <select
          value={section?.id}
          onChange={(event) => setLineId(event.target.value)}
          className={field}
        >
          {sections.map(({ id, title }) => (
            <option key={id} value={id}>
              {title.slice(0, 80)}
            </option>
          ))}
        </select>
      </label>
      <label className="font-semibold">
        Line
        <select value={lineId} onChange={(event) => setLineId(event.target.value)} className={field}>
          {section?.lines.map(({ id, speaker, text }) => (
            <option key={id} value={id}>
              {`${speaker ? `${speaker}: ` : ''}${text}`.slice(0, 80)}
            </option>
          ))}
        </select>
      </label>
      <label className="font-semibold">
        When
        <select value={place} onChange={(event) => setPlace(event.target.value as CuePlace)} className={field}>
          <option value="Before">Before the line</option>
          <option value="After">After the line</option>
        </select>
      </label>
      <label className="font-semibold">
        Word to go on (optional)
        <input value={word} onChange={(event) => setWord(event.target.value)} maxLength={60} autoComplete="off" className={field} />
        <span className="font-normal text-ink-soft">For a cue in the middle of the line.</span>
      </label>
      {isWordGone && (
        <p role="status" className="font-semibold break-words text-danger">
          “{word.trim()}” is not in the chosen line. Choose another line or word, or leave the word empty.
        </p>
      )}
      <label className="font-semibold">
        Standby note (optional)
        <textarea
          value={standbyNote}
          onChange={(event) => setStandbyNote(event.target.value)}
          maxLength={500}
          rows={2}
          className={`${field} py-2`}
        />
      </label>
      <label className="font-semibold">
        Go note (optional)
        <textarea value={goNote} onChange={(event) => setGoNote(event.target.value)} maxLength={500} rows={2} className={`${field} py-2`} />
        <span className="font-normal text-ink-soft">Everyone in your organization can read these.</span>
      </label>
    </SavingForm>
  )
}
