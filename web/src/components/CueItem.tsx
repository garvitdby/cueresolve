import { cueTypeNames, describePlace, type Cue, type CueType } from '../api/cues'
import type { ScriptLine } from '../api/scripts'

/** The name is always written too, so nothing depends on seeing the colour. */
const tapes: Record<CueType, string> = {
  Light: 'border-l-tape-yellow',
  Sound: 'border-l-tape-pink',
  Prop: 'border-l-tape-green',
  Entrance: 'border-l-cue',
  Exit: 'border-l-ink',
  Other: 'border-l-ink-soft',
}

const action = 'min-h-11 min-w-11 shrink-0 font-semibold text-cue underline underline-offset-4'

interface CueItemProps {
  cue: Cue
  /** Left out where the cue stands beside its line. */
  line?: ScriptLine
  onEdit?: (cue: Cue) => void
}

export function CueItem({ cue, line, onEdit }: CueItemProps) {
  const name = `${cueTypeNames[cue.type]} ${cue.number}`
  return (
    <li className={`flex items-start justify-between gap-3 rounded border border-l-8 border-line bg-sheet px-3 py-1 ${tapes[cue.type]}`}>
      <div className="min-w-0 py-2 break-words">
        <p>
          <span className="font-bold">{name}</span> <span className="text-ink-soft">{describePlace(cue)}</span>
        </p>
        {cue.lostLine && <p className="text-ink-soft">Was at: {cue.lostLine}</p>}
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
        <button type="button" aria-label={cue.lostLine ? `Give ${name} a place` : `Edit ${name}`} onClick={() => onEdit(cue)} className={action}>
          {cue.lostLine ? 'Give a place' : 'Edit'}
        </button>
      )}
    </li>
  )
}
