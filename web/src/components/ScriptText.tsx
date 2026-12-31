import type { ScriptLineKind } from '../api/scripts'

interface Props {
  kind: ScriptLineKind
  text: string
  speaker: string | null
  /** Left out while the same person goes on speaking. */
  showsSpeaker: boolean
}

/** One line of a script. */
export function ScriptText({ kind, text, speaker, showsSpeaker }: Props) {
  if (kind === 'Act') return <p className="text-xl font-bold break-words">{text}</p>
  if (kind === 'Scene') return <p className="text-lg font-bold break-words">{text}</p>
  if (kind === 'Direction') return <p className="pl-6 break-words text-ink-soft">{text}</p>
  return (
    <div className="break-words">
      {showsSpeaker && <p className="mt-2 font-bold">{speaker}</p>}
      <p>{text}</p>
    </div>
  )
}
