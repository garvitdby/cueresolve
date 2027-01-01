import { useSyncExternalStore } from 'react'

// Only in memory: reports can mention injuries, so they must not stay on a device.
const drafts = new Map<string, unknown>()
const listeners = new Set<() => void>()

const warn = (event: BeforeUnloadEvent) => event.preventDefault()

function changed() {
  if (drafts.size > 0) window.addEventListener('beforeunload', warn)
  else window.removeEventListener('beforeunload', warn)
  for (const listener of listeners) listener()
}

export function setDraft<T>(key: string, update: (draft: T | undefined) => T | undefined) {
  const next = update(drafts.get(key) as T | undefined)
  if (next === undefined) drafts.delete(key)
  else drafts.set(key, next)
  changed()
}

/** When someone signs out, so the next person does not find them. */
export function forgetDrafts() {
  drafts.clear()
  changed()
}

const subscribe = (listener: () => void) => {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

/** Text that is not saved yet. It survives going to another page of the site, and the browser warns before it closes. */
export const useDraft = <T>(key: string) => useSyncExternalStore(subscribe, () => drafts.get(key) as T | undefined)
