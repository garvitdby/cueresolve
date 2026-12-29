import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import type { Venue } from '../api/schedule'
import { Button } from './Button'
import { ConfirmDialog } from './ConfirmDialog'
import { Dialog } from './Dialog'

interface Props {
  organizationId: string
  /** Left out when adding one. */
  venue?: Venue
  onClose: () => void
}

export function VenueForm({ organizationId, venue, onClose }: Props) {
  const [name, setName] = useState(venue?.name ?? '')
  const [address, setAddress] = useState(venue?.address ?? '')
  const [note, setNote] = useState(venue?.note ?? '')
  const [isDeleting, setIsDeleting] = useState(false)
  const queryClient = useQueryClient()
  const onSuccess = async () => {
    await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
    onClose()
  }

  const save = useMutation({
    mutationFn: async () => {
      const body = { name, address, note }
      const { response, error } = venue
        ? await api.PUT('/api/orgs/{organizationId}/venues/{venueId}', {
            params: { path: { organizationId, venueId: venue.id } },
            body,
          })
        : await api.POST('/api/orgs/{organizationId}/venues', { params: { path: { organizationId } }, body })
      if (!response.ok) throw failure(error, 'The venue was not saved. Please try again.')
    },
    onSuccess,
  })
  const remove = useMutation({
    mutationFn: async (venueId: string) => {
      const { response, error } = await api.DELETE('/api/orgs/{organizationId}/venues/{venueId}', {
        params: { path: { organizationId, venueId } },
      })
      if (!response.ok) throw failure(error, 'The venue was not deleted. Please try again.')
    },
    onSuccess,
  })

  if (venue && isDeleting) {
    return (
      <ConfirmDialog
        title={`Delete ${venue.name}?`}
        action="Delete"
        isDanger
        isPending={remove.isPending}
        error={remove.error?.message}
        onConfirm={() => remove.mutate(venue.id)}
        onClose={onClose}
      >
        <p>Only a venue that no event uses can be deleted.</p>
      </ConfirmDialog>
    )
  }

  return (
    <Dialog title={venue ? 'Edit venue' : 'Add venue'} onClose={onClose}>
      <form
        className="mt-4 grid gap-4"
        onSubmit={(event) => {
          event.preventDefault()
          save.mutate()
        }}
      >
        <label className="font-semibold">
          Name
          <input
            value={name}
            onChange={(event) => setName(event.target.value)}
            required
            maxLength={100}
            autoComplete="off"
            className="field mt-1 w-full font-normal"
          />
        </label>
        <label className="font-semibold">
          Address (optional)
          <textarea
            value={address}
            onChange={(event) => setAddress(event.target.value)}
            maxLength={300}
            rows={2}
            className="field mt-1 w-full py-2 font-normal"
          />
        </label>
        <div>
          <label className="font-semibold">
            Note (optional)
            <textarea
              value={note}
              onChange={(event) => setNote(event.target.value)}
              maxLength={2000}
              rows={3}
              placeholder="Parking, which gate to use, who has the key"
              className="field mt-1 w-full py-2 font-normal"
            />
          </label>
          <p className="text-ink-soft">Everyone in your organization can read this.</p>
        </div>
        {save.isError && (
          <p role="alert" className="font-semibold break-words text-danger">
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
      {venue && (
        <div className="mt-5 border-t border-line pt-3">
          <button
            type="button"
            onClick={() => setIsDeleting(true)}
            className="min-h-11 font-semibold text-danger underline underline-offset-4"
          >
            Delete venue
          </button>
        </div>
      )}
    </Dialog>
  )
}
