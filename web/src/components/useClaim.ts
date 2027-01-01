import { useState } from 'react'
import type { Claim } from '../api/lending'
import { inventoryKey } from '../api/inventory'
import { useSave } from './useSave'

interface Answer {
  response: Response
  error?: unknown
  data?: { conflicts: Claim[] }
}

/** Saves a loan or reservation. Others who need the same things are shown first, and saving again goes ahead. */
export function useClaim(organizationId: string, onClose: () => void, send: (id: string, acceptedConflicts: string[]) => Promise<Answer>) {
  // Chosen here, so trying again after a lost answer does not save it twice.
  const [id] = useState(() => crypto.randomUUID())
  const [conflicts, setConflicts] = useState<Claim[]>([])
  const save = useSave(inventoryKey(organizationId), onClose, async () => {
    const answer = await send(id, conflicts.map((conflict) => conflict.id))
    const found = answer.data?.conflicts ?? []
    setConflicts(found)
    if (found.length > 0) throw new Error('Not saved yet. Change the count or the dates, or save anyway.')
    return answer
  })
  const edit = (apply: () => void) => {
    // What is on its way can no longer be changed, and resetting it would let the form be sent twice.
    if (save.isPending) return
    apply()
    // What was seen for other days or counts is no answer to the new ones.
    setConflicts([])
    save.reset()
  }
  return { save, conflicts, edit }
}
