import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from '../api/client'
import { inventoryKey, photoUrl, type Item } from '../api/inventory'
import { failure } from '../api/organizations'
import { shrinkPhoto } from '../api/shrinkPhoto'

export function ItemPhoto({ organizationId, item, canEdit }: { organizationId: string; item: Item; canEdit: boolean }) {
  const queryClient = useQueryClient()
  const params = { path: { organizationId, itemId: item.id } }
  const save = useMutation({
    /** Without a file, the photo is removed. */
    mutationFn: async (file: File | undefined) => {
      const { response, error } = file
        ? await api.PUT('/api/orgs/{organizationId}/inventory/{itemId}/photo', { params, body: await shrinkPhoto(file) })
        : await api.DELETE('/api/orgs/{organizationId}/inventory/{itemId}/photo', { params })
      if (!response.ok) throw failure(error, file ? 'The photo was not saved. Please try again.' : 'The photo was not removed. Please try again.')
      await queryClient.invalidateQueries({ queryKey: inventoryKey(organizationId) })
    },
  })

  return (
    <div>
      {item.photoId && (
        <img
          src={photoUrl(organizationId, item.photoId, 'photo')}
          alt={item.name}
          className="max-h-96 max-w-full rounded border border-line bg-sheet object-contain"
        />
      )}
      {canEdit && (
        <div className="mt-2 flex flex-wrap items-center gap-x-5">
          <label className="inline-flex min-h-11 cursor-pointer items-center font-semibold text-cue underline underline-offset-4 has-disabled:opacity-60 has-focus-visible:outline-3 has-focus-visible:outline-offset-2 has-focus-visible:outline-cue">
            {item.photoId ? 'Replace photo' : 'Add photo'}
            <input
              type="file"
              accept="image/*"
              disabled={save.isPending}
              onChange={(event) => {
                const chosen = event.target.files?.[0]
                // Cleared so that choosing the same file again still counts as a change.
                event.target.value = ''
                if (chosen) save.mutate(chosen)
              }}
              className="sr-only"
            />
          </label>
          {item.photoId && (
            <button
              type="button"
              disabled={save.isPending}
              onClick={() => save.mutate(undefined)}
              className="min-h-11 font-semibold text-danger underline underline-offset-4 disabled:opacity-60"
            >
              Remove photo
            </button>
          )}
          <span role="status" className="text-ink-soft">
            {save.isPending && 'Saving…'}
          </span>
        </div>
      )}
      {save.isError && (
        <p role="alert" className="mt-2 font-semibold text-danger">
          {save.error.message}
        </p>
      )}
    </div>
  )
}
