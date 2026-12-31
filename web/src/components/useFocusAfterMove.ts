import { useEffect, useRef } from 'react'

/** A menu that moved elsewhere loses the focus. Going on beside its old place keeps the page still. */
export function useFocusAfterMove(tasks: unknown) {
  const next = useRef<string>(undefined)
  useEffect(() => {
    const id = next.current
    next.current = undefined
    if (id && document.activeElement === document.body) document.getElementById(id)?.focus({ preventScroll: true })
  }, [tasks])
  return (elementId: string) => {
    next.current = elementId
  }
}
