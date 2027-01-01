import type { Casting, PlayScene } from './casting'
import { formatTimeOn, type ScheduledEvent } from './schedule'

/** How long before the start someone can be called, as on the server. */
const maxMinutesEarly = 240
const dayMinutes = 24 * 60

/** Minutes from the event's start. Null is the start itself. */
export type Offset = number | null

export interface Call {
  contactId: string
  offset: Offset
}

/** A scene chosen for an event. */
export interface ChosenScene {
  /** Once it is saved. */
  id: string | null
  /** Its heading in the published script. Null when the script has lost it. */
  lineId: string | null
  name: string
  offset: Offset
}

export interface SceneCall extends Call {
  name: string
  /** Such as "Hamlet in Scene 1", one for each part. */
  reasons: string[]
}

const minutes = (time: string) => Number(time.slice(0, 2)) * 60 + Number(time.slice(3, 5))

/** How long an event lasts. Undefined until both times are filled in. */
export const lengthOf = (start: string, end: string) =>
  start && end ? (minutes(end) - minutes(start) + dayMinutes) % dayMinutes || undefined : undefined

/** What the clock shows then, such as 19:30. Empty for the start itself. */
export function clockAt(start: string, offset: Offset) {
  if (offset === null || !start) return ''
  const time = (((minutes(start) + offset) % dayMinutes) + dayMinutes) % dayMinutes
  return `${String(Math.floor(time / 60)).padStart(2, '0')}:${String(time % 60).padStart(2, '0')}`
}

/** A time that is not during the event is before it, when that is allowed. */
export function offsetAt(start: string, end: string, time: string, canBeEarly: boolean): Offset {
  if (!time || !start) return null
  const after = (minutes(time) - minutes(start) + dayMinutes) % dayMinutes
  if (after === 0) return null
  const length = lengthOf(start, end)
  const isEarly = canBeEarly && length !== undefined && after >= length && dayMinutes - after <= maxMinutesEarly
  return isEarly ? after - dayMinutes : after
}

export function isPossible(offset: Offset, length: number | undefined, canBeEarly: boolean) {
  return offset === null || length === undefined || (offset < length && offset >= (canBeEarly ? -maxMinutesEarly : 0))
}

/** Who the scenes need, and when each of them is first needed. */
export function callsFor(scenes: ChosenScene[], casting: Casting, withUnderstudies: boolean) {
  const calls = new Map<string, SceneCall>()
  const uncast = new Set<string>()
  const characters = new Map(casting.characters.map((character) => [character.name, character]))
  for (const { lineId, name: sceneTitle, offset } of scenes) {
    const scene = casting.scenes.find(({ id }) => id !== null && id === lineId)
    for (const character of scene ? [...scene.speaking, ...scene.silent] : []) {
      const people = characters.get(character)?.people ?? []
      if (!people.some(({ part }) => part === 'Main')) uncast.add(character)
      for (const { contactId, name, part } of people) {
        if (!contactId || (part === 'Understudy' && !withUnderstudies)) continue
        const reason = `${character}${part === 'Understudy' ? ' (understudy)' : ''} in ${sceneTitle}`
        const call = calls.get(contactId)
        if (!call) calls.set(contactId, { contactId, name, offset, reasons: [reason] })
        else {
          call.reasons.push(reason)
          if ((offset ?? 0) < (call.offset ?? 0)) call.offset = offset
        }
      }
    }
  }
  return { calls: [...calls.values()], uncast: [...uncast] }
}

/** Changes the calls as the scenes changed, and leaves alone who and what was chosen by hand. */
export function followScenes(calls: Call[], before: Call[], after: Call[], byHand: ReadonlySet<string>): Call[] {
  const was = new Map(before.map((call) => [call.contactId, call.offset]))
  const now = new Map(after.map((call) => [call.contactId, call.offset]))
  const kept = calls
    .filter(({ contactId }) => byHand.has(contactId) || !was.has(contactId) || now.has(contactId))
    .map((call) => {
      const offset = now.get(call.contactId)
      const followed = was.has(call.contactId) && was.get(call.contactId) === call.offset
      return offset !== undefined && followed ? { ...call, offset } : call
    })
  const added = after
    .filter(({ contactId }) => !was.has(contactId) && !byHand.has(contactId) && !calls.some((call) => call.contactId === contactId))
    .map(({ contactId, offset }) => ({ contactId, offset }))
  return [...kept, ...added]
}

/** Only people whose time is not what it was, so saving cannot undo what someone else changed. */
export const changedTimes = (before: Call[], after: Call[]) =>
  after
    .filter(({ contactId, offset }) => (before.find((call) => call.contactId === contactId)?.offset ?? null) !== offset)
    .map(({ contactId, offset }) => ({ contactId, callOffset: offset }))

/** In the order of the script, with the ones it has lost at the end. */
export const inScriptOrder = (scenes: ChosenScene[], all: PlayScene[]) => {
  const place = ({ lineId }: ChosenScene) => {
    const index = all.findIndex(({ id }) => id !== null && id === lineId)
    return index < 0 ? all.length : index
  }
  return [...scenes].sort((a, b) => place(a) - place(b))
}

/** When you are called, if that is not the event's start. */
export function ownCallTime(event: Pick<ScheduledEvent, 'startsAt' | 'called'>) {
  const you = event.called.find(({ isYou }) => isYou)
  return you && you.callOffset !== null ? formatTimeOn(you.startsAt, event.startsAt) : undefined
}
