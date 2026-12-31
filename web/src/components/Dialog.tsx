import { useId, useLayoutEffect, useRef, type ReactNode } from 'react'

/** Render it to open it. The browser's own dialog handles focus and the Escape key. */
export function Dialog({ title, children, onClose }: { title: string; children: ReactNode; onClose: () => void }) {
  const ref = useRef<HTMLDialogElement>(null)
  const titleId = useId()
  // A layout effect closes it while it is still in the page. Only then does the focus go back to what opened it.
  useLayoutEffect(() => {
    const dialog = ref.current
    dialog?.showModal()
    return () => dialog?.close()
  }, [])

  return (
    <dialog
      ref={ref}
      aria-labelledby={titleId}
      onCancel={(event) => {
        event.preventDefault()
        onClose()
      }}
      className="m-auto w-[calc(100%-2.5rem)] max-w-md rounded bg-sheet p-6 text-ink backdrop:bg-ink/60"
    >
      <h2 id={titleId} className="text-xl font-bold break-words">
        {title}
      </h2>
      {children}
    </dialog>
  )
}
