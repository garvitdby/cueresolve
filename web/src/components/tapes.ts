import type { CueType } from '../api/cues'

/** The name is always written too, so nothing depends on seeing the colour. */
export const tapes: Record<CueType, string> = {
  Light: 'border-l-tape-yellow',
  Sound: 'border-l-tape-pink',
  Prop: 'border-l-tape-green',
  Entrance: 'border-l-cue',
  Exit: 'border-l-ink',
  Other: 'border-l-ink-soft',
}
