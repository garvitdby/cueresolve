import { memo, useCallback, useState } from 'react'
import { Link, useOutletContext, useParams } from 'react-router'
import { clashText, peopleNames, sceneName, useCasting, type Character, type PlayScene } from '../api/casting'
import { canManageScripts } from '../api/scripts'
import { Button } from '../components/Button'
import { CastCharacter, NameCharacter, SilentParts } from '../components/CastingForms'
import { LoadError } from '../components/LoadError'
import { NoProduction } from '../components/NoProduction'
import type { CurrentOrganization } from './Organization'

const link = 'inline-flex min-h-11 items-center text-cue underline underline-offset-4'
const action = 'min-h-11 min-w-11 shrink-0 font-semibold text-cue underline underline-offset-4'

type Open = 'add' | { character: Character } | { scene: PlayScene }

export function Casting() {
  const { id: organizationId, role } = useOutletContext<CurrentOrganization>()
  const { productionId = '' } = useParams()
  const { data, isError, refetch } = useCasting(organizationId, productionId)
  const [open, setOpen] = useState<Open>()
  const openScene = useCallback((scene: PlayScene) => setOpen({ scene }), [])

  if (isError && !data) return <LoadError message="The cast did not load." onRetry={refetch} />
  if (data === undefined) return <p role="status">Loading cast…</p>
  if (data === null) return <NoProduction organizationId={organizationId} />

  const { hasScript, characters, scenes } = data
  const canManage = canManageScripts(role)
  const production = `/orgs/${organizationId}/productions/${productionId}`
  const form = { organizationId, productionId, onClose: () => setOpen(undefined) }
  const uncast = characters.filter(({ people }) => !people.some(({ part }) => part === 'Main')).length
  const editScene = canManage ? openScene : undefined

  return (
    <div className="grid gap-10">
      <section aria-labelledby="cast">
        <Link to={production} className={link}>
          Back to the production
        </Link>
        <div className="mt-2 flex flex-wrap items-center justify-between gap-3">
          <h2 id="cast" className="text-xl font-bold">
            Cast
          </h2>
          {canManage && <Button onClick={() => setOpen('add')}>Add a character</Button>}
        </div>
        {!hasScript && (
          <p className="mt-3">
            {canManage
              ? 'Speakers appear here once a script is published. Until then you can add characters yourself.'
              : 'Speakers appear here once a script is published.'}
          </p>
        )}
        {hasScript && characters.length === 0 && <p className="mt-3">Nobody speaks in the script.</p>}
        {characters.length > 0 && (
          <>
            <p className="mt-3">
              {uncast === 0 ? 'Every character has someone to play them.' : `${uncast} of ${characters.length} characters have nobody to play them yet.`}
            </p>
            <ul className="mt-3 max-w-prose divide-y divide-line border-y border-line">
              {characters.map((character) => (
                <li key={character.name} className="flex items-center justify-between gap-4 py-2">
                  <div className="min-w-0">
                    <p className="break-words">
                      <span className="font-semibold">{character.name}</span>{' '}
                      <span className="text-ink-soft">
                        ({character.lines === 0 ? 'does not speak' : `${character.lines} ${character.lines === 1 ? 'line' : 'lines'}`})
                      </span>
                    </p>
                    <p className={`break-words ${character.people.length === 0 ? 'text-ink-soft' : ''}`}>
                      {peopleNames(character.people) || 'Nobody yet'}
                    </p>
                  </div>
                  {canManage && (
                    <button
                      type="button"
                      aria-label={`Cast ${character.name}`}
                      onClick={() => setOpen({ character })}
                      className={action}
                    >
                      Cast
                    </button>
                  )}
                </li>
              ))}
            </ul>
          </>
        )}
      </section>

      {scenes.length > 0 && (
        <section aria-labelledby="scenes">
          <h2 id="scenes" className="text-xl font-bold">
            Who is in which scene
          </h2>
          <p className="mt-2 max-w-prose">
            Speakers come from the script.
            {canManage && ' Edit a scene to add characters who are on stage without speaking.'}
          </p>
          <SceneTable scenes={scenes} characters={characters} onEdit={editScene} />
          <SceneList scenes={scenes} characters={characters} onEdit={editScene} />
        </section>
      )}

      {open === 'add' && <NameCharacter {...form} />}
      {typeof open === 'object' && 'character' in open && <CastCharacter {...form} character={open.character} />}
      {typeof open === 'object' && 'scene' in open && <SilentParts {...form} scene={open.scene} characters={characters} />}
    </div>
  )
}

interface ScenesProps {
  scenes: PlayScene[]
  characters: Character[]
  /** Left out for people who may not change it. */
  onEdit?: (scene: PlayScene) => void
}

function EditScene({ scene, onEdit }: { scene: PlayScene; onEdit: ScenesProps['onEdit'] }) {
  // What comes before the first heading has nothing to hang a silent character on.
  if (!onEdit || !scene.id) return null
  return (
    <button type="button" aria-label={`Edit ${sceneName(scene)}`} onClick={() => onEdit(scene)} className={action}>
      Edit
    </button>
  )
}

function Clashes({ scene }: { scene: PlayScene }) {
  return scene.clashes.map((clash) => (
    <p key={clash.characters.join()} className="font-semibold break-words text-danger">
      {clashText(clash)}
    </p>
  ))
}

/** Too wide for a phone, which shows SceneList instead. Drawn only when the cast changes, because it can have thousands of cells. */
const SceneTable = memo(function SceneTable({ scenes, characters, onEdit }: ScenesProps) {
  return (
    <div className="mt-4 hidden md:block">
      <p aria-hidden className="text-ink-soft">
        ● speaks, ○ on stage without speaking
      </p>
      {/* Focusable, so it can be scrolled with the keyboard. */}
      <div tabIndex={0} role="region" aria-labelledby="scenes" className="mt-2 max-h-[80vh] overflow-auto border border-line bg-sheet">
        <table className="border-separate border-spacing-0">
          <thead>
            <tr>
              <th scope="col" className="sticky top-0 left-0 z-20 min-w-64 border-r border-b border-line bg-sheet p-3 text-left">
                Scene
              </th>
              {characters.map(({ name }) => (
                <th key={name} scope="col" className="sticky top-0 z-10 max-w-40 border-b border-line bg-sheet p-3 align-bottom break-words">
                  {name}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {scenes.map((scene, index) => (
              <tr key={scene.id ?? index}>
                <th
                  scope="row"
                  className="sticky left-0 z-10 w-80 max-w-80 border-r border-b border-line bg-sheet px-3 py-1 text-left font-normal"
                >
                  <div className="flex items-center justify-between gap-3">
                    <span className="min-w-0 py-2 break-words">{sceneName(scene)}</span>
                    <EditScene scene={scene} onEdit={onEdit} />
                  </div>
                  <Clashes scene={scene} />
                </th>
                {characters.map(({ name }) => {
                  const mark = scene.speaking.includes(name) ? ['●', 'speaks'] : scene.silent.includes(name) ? ['○', 'on stage'] : undefined
                  return (
                    <td key={name} className="border-b border-line p-3 text-center">
                      {mark && (
                        <>
                          <span aria-hidden>{mark[0]}</span>
                          <span className="sr-only">{mark[1]}</span>
                        </>
                      )}
                    </td>
                  )
                })}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  )
})

const SceneList = memo(function SceneList({ scenes, characters, onEdit }: ScenesProps) {
  const people = new Map(characters.map((character) => [character.name, character.people]))
  return (
    <ul className="mt-4 divide-y divide-line border-y border-line md:hidden">
      {scenes.map((scene, index) => (
        <li key={scene.id ?? index} className="py-2">
          <div className="flex items-center justify-between gap-4">
            <h3 className="min-w-0 font-bold break-words">{sceneName(scene)}</h3>
            <EditScene scene={scene} onEdit={onEdit} />
          </div>
          <Clashes scene={scene} />
          {scene.speaking.length + scene.silent.length === 0 && <p className="text-ink-soft">Nobody yet</p>}
          <ul>
            {[...scene.speaking, ...scene.silent].map((name) => (
              <li key={name} className="break-words">
                {name}
                {scene.silent.includes(name) && ' (does not speak)'}
                <span className="text-ink-soft">: {peopleNames(people.get(name) ?? []) || 'nobody yet'}</span>
              </li>
            ))}
          </ul>
        </li>
      ))}
    </ul>
  )
})
