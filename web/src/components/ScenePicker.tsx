import { sceneName, type Casting } from '../api/casting'
import { inScriptOrder, isPossible, lengthOf, type ChosenScene } from '../api/sceneCalls'
import { Choice } from './Choice'
import { TimeOffset } from './TimeOffset'

interface Props {
  casting: Casting
  start: string
  end: string
  scenes: ChosenScene[]
  onScenes: (scenes: ChosenScene[]) => void
  withUnderstudies: boolean
  onUnderstudies: (withUnderstudies: boolean) => void
}

/** Chooses the scenes an event is about. Who is called follows from them. */
export function ScenePicker({ casting, start, end, scenes, onScenes, withUnderstudies, onUnderstudies }: Props) {
  const all = casting.scenes.flatMap((scene) => (scene.id === null ? [] : [{ id: scene.id, name: sceneName(scene) }]))
  const lost = scenes.filter(({ lineId }) => !all.some(({ id }) => id === lineId))
  const length = lengthOf(start, end)

  const row = (key: string, name: string, chosen: ChosenScene | undefined, add: () => void, note?: string) => (
    <li key={key} className="py-1">
      <div className="flex items-center gap-3">
        <label className="flex min-h-11 min-w-0 grow items-center gap-3">
          <input
            type="checkbox"
            checked={!!chosen}
            onChange={() => (chosen ? onScenes(scenes.filter((scene) => scene !== chosen)) : add())}
            className="size-5 shrink-0 accent-cue"
          />
          <span className="min-w-0 break-words">
            {name}
            {note && <span className="block text-ink-soft">{note}</span>}
          </span>
        </label>
        {chosen && (
          <TimeOffset
            label={`Start of ${name} (optional)`}
            start={start}
            end={end}
            offset={chosen.offset}
            onChange={(offset) => onScenes(scenes.map((scene) => (scene === chosen ? { ...scene, offset } : scene)))}
          />
        )}
      </div>
      {chosen && !isPossible(chosen.offset, length, false) && (
        <p role="alert" className="font-semibold text-danger">
          Choose a time during the event.
        </p>
      )}
    </li>
  )

  return (
    <fieldset className="min-w-0">
      <legend className="font-semibold">Scenes (optional)</legend>
      <p className="text-ink-soft">
        Choosing scenes calls the people who are in them. With a time for each scene, people are called for their first one.
      </p>
      <ul className="mt-1 max-h-80 divide-y divide-line overflow-y-auto border-y pr-1 border-line">
        {all.map(({ id, name }) =>
          row(
            id,
            name,
            scenes.find(({ lineId }) => lineId === id),
            () => onScenes(inScriptOrder([...scenes, { id: null, lineId: id, name, offset: null }], casting.scenes)),
          ),
        )}
        {lost.map((scene, index) => row(scene.id ?? `lost-${index}`, scene.name, scene, () => {}, 'Not in the current script'))}
      </ul>
      {scenes.length > 0 && <Choice type="checkbox" label="Call understudies too" checked={withUnderstudies} onChange={onUnderstudies} />}
    </fieldset>
  )
}
