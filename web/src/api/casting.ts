import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import { productionsKey } from './productions'
import type { components } from './schema'

export type Casting = components['schemas']['CastingResponse']
export type Character = components['schemas']['CharacterResponse']
export type CastPerson = components['schemas']['CastPersonResponse']
export type CastingPart = components['schemas']['CastingPart']
export type PlayScene = components['schemas']['PlaySceneResponse']

export const castingKey = (organizationId: string, productionId: string) => [...productionsKey(organizationId), productionId, 'casting']

/** Null when the production does not exist. */
export function useCasting(organizationId: string, productionId: string) {
  return useQuery({
    queryKey: castingKey(organizationId, productionId),
    enabled: productionId !== '',
    queryFn: async () => {
      const { data, response } = await api.GET('/api/orgs/{organizationId}/productions/{productionId}/casting', {
        params: { path: { organizationId, productionId } },
      })
      if (response.status === 404) return null
      if (!data) throw new Error('Could not load the cast')
      return data
    },
  })
}

/** Such as "ACT I, Scene 2". */
export const sceneName = ({ act, title }: Pick<PlayScene, 'act' | 'title'>) =>
  title === null ? 'Before the first heading' : act ? `${act}, ${title}` : title

/** Such as "Ravi (you), Asha (understudy)". */
export const peopleNames = (people: CastPerson[]) =>
  people
    .map(({ name, part, isYou }) => {
      const notes = [isYou && 'you', part === 'Understudy' && 'understudy'].filter(Boolean)
      return notes.length > 0 ? `${name} (${notes.join(', ')})` : name
    })
    .join(', ')

const list = new Intl.ListFormat('en', { type: 'conjunction' })
export const clashText = ({ person, characters }: PlayScene['clashes'][number]) =>
  `${person} plays ${list.format(characters)} in this scene.`

/** What differs between two lists of names, so saving cannot undo what someone else changed. */
export const changedNames = (before: string[], after: string[]) => ({
  added: after.filter((name) => !before.includes(name)),
  removed: before.filter((name) => !after.includes(name)),
})

type Parts = Record<string, CastingPart | null>

/** Only the people whose part is not what it was when the form was opened. */
export const changedParts = (before: CastPerson[], after: Parts) =>
  Object.entries(after)
    .filter(([contactId, part]) => (before.find((person) => person.contactId === contactId)?.part ?? null) !== part)
    .map(([contactId, part]) => ({ contactId, part }))
