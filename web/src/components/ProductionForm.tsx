import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useNavigate } from 'react-router'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { statuses, statusNames, type Production, type ProductionStatus } from '../api/productions'
import { Button } from './Button'
import { ConfirmDialog } from './ConfirmDialog'
import { Dialog } from './Dialog'

interface Props {
  organizationId: string
  /** Left out when creating one. */
  production?: Production
  onClose: () => void
}

export function ProductionForm({ organizationId, production, onClose }: Props) {
  const [title, setTitle] = useState(production?.title ?? '')
  const [description, setDescription] = useState(production?.description ?? '')
  const [status, setStatus] = useState<ProductionStatus>(production?.status ?? 'Planning')
  const [opensOn, setOpensOn] = useState(production?.opensOn ?? '')
  const [closesOn, setClosesOn] = useState(production?.closesOn ?? '')
  const [isDeleting, setIsDeleting] = useState(false)
  const queryClient = useQueryClient()
  const navigate = useNavigate()

  const save = useMutation({
    mutationFn: async () => {
      const body = { title, description, status, opensOn: opensOn || null, closesOn: closesOn || null }
      if (production) {
        const { response, error } = await api.PUT('/api/orgs/{organizationId}/productions/{productionId}', {
          params: { path: { organizationId, productionId: production.id } },
          body,
        })
        if (!response.ok) throw failure(error, 'The production was not saved. Please try again.')
        return
      }
      const { data, error } = await api.POST('/api/orgs/{organizationId}/productions', {
        params: { path: { organizationId } },
        body,
      })
      if (!data) throw failure(error, 'The production was not saved. Please try again.')
      return data.id
    },
    onSuccess: async (createdId) => {
      await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
      onClose()
      if (createdId) navigate(`/orgs/${organizationId}/productions/${createdId}`)
    },
  })

  if (production && isDeleting) return <DeleteProduction {...{ organizationId, production, onClose }} />

  return (
    <Dialog title={production ? 'Edit production' : 'New production'} onClose={onClose}>
      <form
        className="mt-4 grid gap-4"
        onSubmit={(event) => {
          event.preventDefault()
          save.mutate()
        }}
      >
        <label className="font-semibold">
          Title
          <input
            value={title}
            onChange={(event) => setTitle(event.target.value)}
            required
            maxLength={200}
            autoComplete="off"
            className="field mt-1 w-full font-normal"
          />
        </label>
        <label className="font-semibold">
          Status
          <select
            value={status}
            onChange={(event) => setStatus(event.target.value as ProductionStatus)}
            className="field mt-1 w-full font-normal"
          >
            {statuses.map((option) => (
              <option key={option} value={option}>
                {statusNames[option]}
              </option>
            ))}
          </select>
        </label>
        <div className="grid gap-4 sm:grid-cols-2">
          <label className="min-w-0 font-semibold">
            Opens
            <input
              type="date"
              value={opensOn}
              onChange={(event) => setOpensOn(event.target.value)}
              max="9999-12-31"
              className="field mt-1 w-full font-normal"
            />
          </label>
          <label className="min-w-0 font-semibold">
            Closes
            <input
              type="date"
              value={closesOn}
              onChange={(event) => setClosesOn(event.target.value)}
              min={opensOn || undefined}
              max="9999-12-31"
              className="field mt-1 w-full font-normal"
            />
          </label>
        </div>
        <label className="font-semibold">
          Description
          <textarea
            value={description}
            onChange={(event) => setDescription(event.target.value)}
            maxLength={2000}
            rows={3}
            className="field mt-1 w-full py-2 font-normal"
          />
        </label>
        {save.isError && (
          <p role="alert" className="font-semibold text-danger">
            {save.error.message}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button look="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" disabled={save.isPending}>
            Save
          </Button>
        </div>
      </form>
      {production && (
        <div className="mt-5 border-t border-line pt-3">
          <button
            type="button"
            onClick={() => setIsDeleting(true)}
            className="min-h-11 font-semibold text-danger underline underline-offset-4"
          >
            Delete production
          </button>
        </div>
      )}
    </Dialog>
  )
}

function DeleteProduction({ organizationId, production, onClose }: Required<Props>) {
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const remove = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.DELETE('/api/orgs/{organizationId}/productions/{productionId}', {
        params: { path: { organizationId, productionId: production.id } },
      })
      if (!response.ok) throw failure(error, 'The production was not deleted. Please try again.')
    },
    onSuccess: async () => {
      // Left first, or the page would ask for a production that is gone.
      navigate(`/orgs/${organizationId}/productions`)
      await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
    },
  })
  return (
    <ConfirmDialog
      title={`Delete ${production.title}?`}
      action="Delete"
      isDanger
      isPending={remove.isPending}
      error={remove.error?.message}
      onConfirm={() => remove.mutate()}
      onClose={onClose}
    >
      <p>The production, its team list, its tasks and all its events in the calendar are deleted for good. The people stay in your contacts.</p>
      <p className="mt-3">To keep a record of it, cancel and set its status to Finished or Cancelled instead.</p>
    </ConfirmDialog>
  )
}
