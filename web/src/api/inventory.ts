import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import type { Role } from './organizations'
import type { components } from './schema'

export type Item = components['schemas']['ItemResponse']
export type ItemDetails = components['schemas']['ItemDetails']
export type ItemCategory = Item['category']
export type ItemCondition = Item['condition']

export const categoryNames: Record<ItemCategory, string> = {
  Prop: 'Prop',
  Costume: 'Costume',
  Set: 'Set',
  Furniture: 'Furniture',
  Lights: 'Lights',
  Sound: 'Sound',
  Other: 'Other',
}
export const conditionNames: Record<ItemCondition, string> = {
  Good: 'Good',
  Worn: 'Worn',
  NeedsRepair: 'Needs repair',
  Unusable: 'Unusable',
}

export const canManageInventory = (role: Role) => role === 'Admin' || role === 'ProductionManager' || role === 'StageManager'

export const inventoryKey = (organizationId: string) => ['organizations', organizationId, 'inventory']

export function useItems(organizationId: string) {
  return useQuery({
    queryKey: inventoryKey(organizationId),
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/inventory', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load the inventory')
      return data
    },
  })
}

export const photoUrl = (organizationId: string, photoId: string, size: 'photo' | 'thumbnail') =>
  `/api/orgs/${organizationId}/inventory/photos/${photoId}${size === 'thumbnail' ? '/thumbnail' : ''}`

/** Such as "12 · Size M · Green trunk". The count is left out when there is only one. */
export const describeItem = (item: Pick<ItemDetails, 'count' | 'size' | 'place'>) =>
  [item.count > 1 && `${item.count} pieces`, item.size && `Size: ${item.size}`, item.place && `Kept in: ${item.place}`].filter(Boolean).join(' · ')

export interface ItemFilter {
  search: string
  category: string
  place: string
  isRetired: boolean
}

export function filterItems(items: Item[], { search, category, place, isRetired }: ItemFilter) {
  const words = search.normalize('NFC').toLowerCase().split(/\s+/).filter(Boolean)
  return items.filter((item) => {
    const text = [item.code, item.name, item.size, item.place, item.note].join(' ').normalize('NFC').toLowerCase()
    return (
      item.isRetired === isRetired &&
      (!category || item.category === category) &&
      (!place || samePlace(item.place, place)) &&
      words.every((word) => text.includes(word))
    )
  })
}

const samePlace = (a: string | null, b: string) => a?.toLowerCase() === b.toLowerCase()

/** "Trunk" and "trunk" are one place, as first written. */
export function placesOf(items: Item[]) {
  const places = new Map<string, string>()
  for (const { place } of items) if (place && !places.has(place.toLowerCase())) places.set(place.toLowerCase(), place)
  return [...places.values()].sort((a, b) => a.localeCompare(b))
}
