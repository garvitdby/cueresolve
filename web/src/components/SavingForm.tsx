import type { ReactNode } from 'react'
import { Button } from './Button'
import { Dialog } from './Dialog'
import type { useSave } from './useSave'

interface Props {
  title: string
  save: ReturnType<typeof useSave>
  children: ReactNode
  footer?: ReactNode
  canSave?: boolean
  /** What the button says. */
  action?: string
}

export function SavingForm({ title, save, children, footer, canSave = true, action = 'Save' }: Props) {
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
            {action}
          </Button>
        </div>
      </form>
      {footer}
    </Dialog>
  )
}
