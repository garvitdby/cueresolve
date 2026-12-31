import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { scriptKey } from '../api/scripts'
import { Button } from './Button'
import { Dialog } from './Dialog'

interface Props {
  organizationId: string
  productionId: string
  versionId: string
  speakers: string[]
  onClose: () => void
}

export function RenameSpeaker({ organizationId, productionId, versionId, speakers, onClose }: Props) {
  const queryClient = useQueryClient()
  const [from, setFrom] = useState(speakers[0])
  const [to, setTo] = useState('')
  const rename = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.PUT(
        '/api/orgs/{organizationId}/productions/{productionId}/script/versions/{versionId}/speakers',
        { params: { path: { organizationId, productionId, versionId } }, body: { from, to } },
      )
      if (!response.ok) throw failure(error, 'The name was not changed. Please try again.')
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: scriptKey(organizationId, productionId) })
      onClose()
    },
  })
  // Closing while it is being saved would let the answer close the next form.
  const close = () => {
    if (rename.isPending) return
    if (rename.isError) void queryClient.invalidateQueries({ queryKey: scriptKey(organizationId, productionId) })
    onClose()
  }
  const joins = to.trim() !== from && speakers.includes(to.trim())

  return (
    <Dialog title="Rename a speaker" onClose={close}>
      <form
        className="mt-4 grid gap-4"
        onSubmit={(event) => {
          event.preventDefault()
          rename.mutate()
        }}
      >
        <label className="font-semibold">
          Speaker
          <select value={from} onChange={(event) => setFrom(event.target.value)} className="field mt-1 w-full font-normal">
            {speakers.map((name) => (
              <option key={name}>{name}</option>
            ))}
          </select>
        </label>
        <label className="font-semibold">
          New name
          <input
            value={to}
            onChange={(event) => setTo(event.target.value)}
            required
            maxLength={60}
            autoComplete="off"
            className="field mt-1 w-full font-normal"
          />
        </label>
        {joins && <p role="status">There already is a speaker with this name. The two become one, which cannot be undone.</p>}
        {rename.isError && (
          <p role="alert" className="font-semibold break-words text-danger">
            {rename.error.message}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button look="secondary" onClick={close} disabled={rename.isPending}>
            Cancel
          </Button>
          <Button type="submit" disabled={rename.isPending}>
            Rename
          </Button>
        </div>
      </form>
    </Dialog>
  )
}
