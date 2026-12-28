import { useEffect, useId, useRef, type ReactNode } from 'react'
import { Button } from './Button'

interface Props {
  title: string
  children: ReactNode
  action: string
  isDanger?: boolean
  isPending: boolean
  error?: string
  onConfirm: () => void
  onClose: () => void
}

/** Render it to open it. The browser's own dialog handles focus and the Escape key. */
export function ConfirmDialog({ title, children, action, isDanger, isPending, error, onConfirm, onClose }: Props) {
  const ref = useRef<HTMLDialogElement>(null)
  const titleId = useId()
  useEffect(() => {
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
      <div className="mt-3 break-words">{children}</div>
      {error && (
        <p role="alert" className="mt-3 font-semibold text-danger">
          {error}
        </p>
      )}
      <div className="mt-6 flex flex-wrap justify-end gap-3">
        <Button look="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button look={isDanger ? 'danger' : 'primary'} onClick={onConfirm} disabled={isPending}>
          {action}
        </Button>
      </div>
    </dialog>
  )
}
