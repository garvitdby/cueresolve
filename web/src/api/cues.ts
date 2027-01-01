import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import { productionsKey } from './productions'
import type { components } from './schema'
import type { ScriptLine } from './scripts'

export type Cue = components['schemas']['CueResponse']
export type CueType = components['schemas']['CueType']
export type CuePlace = components['schemas']['CuePlace']

export const cueTypeNames: Record<CueType, string> = {
  Light: 'Light',
  Sound: 'Sound',
  Prop: 'Prop',
  Entrance: 'Entrance',
  Exit: 'Exit',
  Other: 'Other',
}
export const cueTypes = Object.keys(cueTypeNames) as CueType[]

export const cuesKey = (organizationId: string, productionId: string) => [...productionsKey(organizationId), productionId, 'cues']

/** Null when the production does not exist. */
export function useCues(organizationId: string, productionId: string) {
  return useQuery({
    queryKey: cuesKey(organizationId, productionId),
    // A big show has hundreds, so they are not loaded again each time the window gets the focus.
    staleTime: 60_000,
    queryFn: async () => {
      const { data, response } = await api.GET('/api/orgs/{organizationId}/productions/{productionId}/cues', {
        params: { path: { organizationId, productionId } },
      })
      if (response.status === 404) return null
      if (!data) throw new Error('Could not load the cues')
      return data
    },
  })
}

type Line = Pick<ScriptLine, 'id' | 'text'>
type Spot = Pick<Cue, 'lineId' | 'place' | 'word'>

// Hindi writes vowels as marks on the letter, so those belong to the word too.
const inWord = /[\p{L}\p{M}\p{N}]/u

/** Where a word stands in a line. "art" is not in "heart", unless it stands nowhere by itself. */
function findWord(text: string, word: string) {
  const [line, wanted] = [text.toLowerCase(), word.trim().toLowerCase()]
  for (let at = line.indexOf(wanted); wanted && at >= 0; at = line.indexOf(wanted, at + 1))
    if (!inWord.test(line[at - 1] ?? ' ') && !inWord.test(line[at + wanted.length] ?? ' ')) return at
  return line.indexOf(wanted)
}

/** Whether someone says the word a cue goes on. */
export const hasWord = (text: string, word: string) => findWord(text, word) >= 0

/** Compares two places in the script. One on a word comes between those before its line and those after it. */
function byPlace(lines: Line[]) {
  const places = new Map(lines.map(({ id }, index) => [id, index]))
  const step = ({ place, word }: Spot) => (word ? 1 : place === 'Before' ? 0 : 2)
  const inLine = ({ lineId, word }: Spot) => (word ? findWord(lines[places.get(lineId)!]?.text ?? '', word) : 0)
  return (a: Spot, b: Spot) =>
    (places.get(a.lineId) ?? lines.length) - (places.get(b.lineId) ?? lines.length) || step(a) - step(b) || inLine(a) - inLine(b)
}

/** In the order they are called. Leaves out cues on lines that are not among these. */
export function inShowOrder(cues: Cue[], lines: Line[]) {
  const known = new Set(lines.map(({ id }) => id))
  const compare = byPlace(lines)
  return cues.filter(({ lineId }) => known.has(lineId)).sort((a, b) => compare(a, b) || a.number - b.number)
}

/** Such as "On “castle”". */
export const describePlace = ({ place, word }: Pick<Cue, 'place' | 'word'>) =>
  word ? `On “${word}”` : place === 'Before' ? 'Before the line' : 'After the line'

const maxNumber = 9999.99
const round = (number: number) => Math.round(number * 100) / 100

/**
 * The next free number for a new cue of this type in this place: the next whole one, or a decimal between its neighbours.
 * @param cues in show order
 */
export function suggestNumber(cues: Cue[], lines: Line[], cue: Spot & Pick<Cue, 'type'>) {
  const same = cues.filter(({ type }) => type === cue.type)
  const compare = byPlace(lines)
  const following = same.find((other) => compare(other, cue) > 0)?.number ?? Infinity
  const previous = same.filter((other) => compare(other, cue) <= 0).at(-1)?.number ?? 0
  const taken = new Set(same.map(({ number }) => number))
  const candidates = [Math.floor(previous) + 1, ...[0.5, 0.1, 0.01].map((gap) => round(previous + gap))]
  const between = candidates.find((number) => number < following && !taken.has(number))
  // Numbers that do not follow the order of the script leave nothing sensible in between.
  return Math.min(between ?? Math.floor(Math.max(...taken, 0)) + 1, maxNumber)
}
