import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState, type ReactNode } from 'react'
import { api } from '../api/client'
import {
  castingKey,
  changedNames,
  changedParts,
  sceneName,
  type CastingPart,
  type Character,
  type PlayScene,
} from '../api/casting'
import { failure } from '../api/organizations'
import { useProduction, type TeamEntry } from '../api/productions'
import { Button } from './Button'
import { ConfirmDialog } from './ConfirmDialog'
import { Dialog } from './Dialog'
import { LoadError } from './LoadError'

interface Props {
  organizationId: string
  productionId: string
  onClose: () => void
}

/** Saves, loads the cast again and closes. */
function useCastingSave({ organizationId, productionId, onClose }: Props, save: () => Promise<{ response: Response; error?: unknown }>) {
  const queryClient = useQueryClient()
  const reload = () => queryClient.invalidateQueries({ queryKey: castingKey(organizationId, productionId) })
  const mutation = useMutation({
    mutationFn: async () => {
      const { response, error } = await save()
      if (!response.ok) throw failure(error, 'This was not saved. Please try again.')
    },
    onSuccess: async () => {
      await reload()
      onClose()
    },
  })
  // Closing while it is being saved would let the answer close the next form.
  const close = () => {
    if (mutation.isPending) return
    // What was refused may be about something that changed meanwhile.
    if (mutation.isError) void reload()
    onClose()
  }
  return { ...mutation, close }
}

interface FormProps {
  title: string
  save: ReturnType<typeof useCastingSave>
  children: ReactNode
  footer?: ReactNode
  canSave?: boolean
}

function CastingForm({ title, save, children, footer, canSave = true }: FormProps) {
  return (
    <Dialog title={title} onClose={save.close}>
      <form
        className="mt-4 grid gap-4"
        onSubmit={(event) => {
          event.preventDefault()
          save.mutate()
        }}
      >
        {children}
        {save.isError && (
          <p role="alert" className="font-semibold break-words text-danger">
            {save.error.message}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button look="secondary" onClick={save.close} disabled={save.isPending}>
            Cancel
          </Button>
          <Button type="submit" disabled={save.isPending || !canSave}>
            Save
          </Button>
        </div>
      </form>
      {footer}
    </Dialog>
  )
}

/** Someone in two departments is one person. Actors come first, because they are cast most. */
function peopleOf(team: TeamEntry[]) {
  const people = new Map<string, string>()
  const actorsFirst = [...team].sort((a, b) => Number(b.department === 'Cast') - Number(a.department === 'Cast'))
  for (const { contactId, name } of actorsFirst) if (contactId) people.set(contactId, name)
  return people
}

export function CastCharacter({ character, ...props }: Props & { character: Character }) {
  const { organizationId, productionId } = props
  const production = useProduction(organizationId, productionId)
  // As the form was opened. Loading the cast again meanwhile must not change what counts as a change.
  const [opened] = useState(character)
  const [parts, setParts] = useState<Record<string, CastingPart | null>>(() =>
    Object.fromEntries(opened.people.flatMap(({ contactId, part }) => (contactId ? [[contactId, part]] : []))),
  )
  const [step, setStep] = useState<'rename' | 'delete'>()
  const save = useCastingSave(props, () =>
    api.PUT('/api/orgs/{organizationId}/productions/{productionId}/casting', {
      params: { path: { organizationId, productionId } },
      body: { name: opened.name, changes: changedParts(opened.people, parts) },
    }),
  )
  if (step === 'rename') return <NameCharacter {...props} character={opened} />
  if (step === 'delete') return <DeleteCharacter {...props} character={opened} />

  const team = peopleOf(production.data?.team ?? [])
  const nameOf = (contactId: string) =>
    opened.people.find((person) => person.contactId === contactId)?.name ?? team.get(contactId) ?? 'Someone'
  const others = [...team].filter(([contactId]) => !(contactId in parts))

  return (
    <CastingForm
      title={`Who plays ${opened.name}?`}
      save={save}
      footer={
        opened.lines === 0 && (
          <div className="mt-5 flex flex-wrap gap-x-6 border-t border-line pt-3">
            <button
              type="button"
              disabled={save.isPending}
              onClick={() => setStep('rename')}
              className="min-h-11 font-semibold text-cue underline underline-offset-4"
            >
              Rename character
            </button>
            <button
              type="button"
              disabled={save.isPending}
              onClick={() => setStep('delete')}
              className="min-h-11 font-semibold text-danger underline underline-offset-4"
            >
              Delete character
            </button>
          </div>
        )
      }
    >
      {Object.entries(parts).map(([contactId, part]) => (
        <label key={contactId} className="font-semibold break-words">
          {nameOf(contactId)}
          <select
            value={part ?? ''}
            onChange={(event) => setParts({ ...parts, [contactId]: (event.target.value || null) as CastingPart | null })}
            className="field mt-1 w-full font-normal"
          >
            <option value="Main">Plays the part</option>
            <option value="Understudy">Understudy</option>
            <option value="">Not in this part</option>
          </select>
        </label>
      ))}
      {production.isError && !production.data && <LoadError message="The team did not load." onRetry={production.refetch} />}
      {production.data && team.size === 0 && <p>Nobody is in the team yet. Add people to the team of this production first.</p>}
      {others.length > 0 && (
        <label className="font-semibold">
          Add someone from the team
          <select
            value=""
            // The first one plays the part, whoever comes after most likely covers it.
            onChange={(event) =>
              setParts({ ...parts, [event.target.value]: Object.values(parts).includes('Main') ? 'Understudy' : 'Main' })
            }
            className="field mt-1 w-full font-normal"
          >
            <option value="">Choose a person</option>
            {others.map(([contactId, name]) => (
              <option key={contactId} value={contactId}>
                {name}
              </option>
            ))}
          </select>
        </label>
      )}
    </CastingForm>
  )
}

/** Adds a character, or renames one who does not speak. */
export function NameCharacter({ character, ...props }: Props & { character?: Character }) {
  const { organizationId, productionId } = props
  const [name, setName] = useState(character?.name ?? '')
  const save = useCastingSave(props, () =>
    character?.id
      ? api.PUT('/api/orgs/{organizationId}/productions/{productionId}/casting/characters/{characterId}', {
          params: { path: { organizationId, productionId, characterId: character.id } },
          body: { name },
        })
      : api.POST('/api/orgs/{organizationId}/productions/{productionId}/casting/characters', {
          params: { path: { organizationId, productionId } },
          body: { name },
        }),
  )
  return (
    <CastingForm title={character ? `Rename ${character.name}` : 'Add a character'} save={save}>
      <p>
        {character
          ? 'If the script now calls them something else, enter that name. The people who play them move with it.'
          : 'Whoever speaks in the published script is already here. Add those who do not speak.'}
      </p>
      <label className="font-semibold">
        Name
        <input
          value={name}
          onChange={(event) => setName(event.target.value)}
          required
          maxLength={60}
          autoComplete="off"
          className="field mt-1 w-full font-normal"
        />
      </label>
    </CastingForm>
  )
}

function DeleteCharacter({ character, ...props }: Props & { character: Character }) {
  const { organizationId, productionId } = props
  const remove = useCastingSave(props, () =>
    api.DELETE('/api/orgs/{organizationId}/productions/{productionId}/casting/characters/{characterId}', {
      params: { path: { organizationId, productionId, characterId: character.id! } },
    }),
  )
  return (
    <ConfirmDialog
      title={`Delete ${character.name}?`}
      action="Delete"
      isDanger
      isPending={remove.isPending}
      error={remove.error?.message}
      onConfirm={() => remove.mutate()}
      onClose={remove.close}
    >
      <p>Who plays them, and the scenes they were ticked in, are lost too. The people stay in the team.</p>
    </ConfirmDialog>
  )
}

export function SilentParts({ scene, characters, ...props }: Props & { scene: PlayScene; characters: Character[] }) {
  const { organizationId, productionId } = props
  const [opened] = useState(scene)
  const [present, setPresent] = useState(scene.silent)
  const save = useCastingSave(props, () =>
    api.PUT('/api/orgs/{organizationId}/productions/{productionId}/casting/scenes/{lineId}', {
      params: { path: { organizationId, productionId, lineId: opened.id! } },
      body: changedNames(opened.silent, present),
    }),
  )
  const others = characters.filter(({ name }) => !opened.speaking.includes(name))
  return (
    <CastingForm title={sceneName(opened)} save={save} canSave={others.length > 0}>
      <p>{opened.speaking.length > 0 ? `Speaking: ${opened.speaking.join(', ')}.` : 'Nobody speaks in this scene.'}</p>
      {others.length === 0 ? (
        <p>Every character speaks here. Add a character first to put someone silent in the scene.</p>
      ) : (
        <fieldset>
          <legend className="font-semibold">On stage without speaking</legend>
          <div className="mt-1 max-h-72 overflow-y-auto rounded border border-line">
            {others.map(({ name }) => (
              <label key={name} className="flex min-h-11 items-center gap-3 px-3 has-checked:bg-floor">
                <input
                  type="checkbox"
                  checked={present.includes(name)}
                  onChange={(event) => setPresent(event.target.checked ? [...present, name] : present.filter((other) => other !== name))}
                  className="size-5 shrink-0"
                />
                <span className="min-w-0 py-1 break-words">{name}</span>
              </label>
            ))}
          </div>
        </fieldset>
      )}
    </CastingForm>
  )
}
