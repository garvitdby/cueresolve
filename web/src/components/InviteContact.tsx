import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { api } from '../api/client'
import type { Contact } from '../api/contacts'
import { failure, roleNames, roles, type Role } from '../api/organizations'
import { Button } from './Button'
import { Dialog } from './Dialog'
import { NewLink } from './NewLink'

interface Props {
  organization: { id: string; name: string; role: Role }
  contact: Contact
  onClose: () => void
}

/** Makes a link that works once and ties whoever uses it to this contact. */
export function InviteContact({ organization, contact, onClose }: Props) {
  const [role, setRole] = useState<Role>('Cast')
  const queryClient = useQueryClient()
  const create = useMutation({
    mutationFn: async () => {
      const { data, error } = await api.POST('/api/orgs/{organizationId}/invites', {
        params: { path: { organizationId: organization.id } },
        body: { role, expiresInDays: 7, maxUses: 1, contactId: contact.id },
      })
      if (!data) throw failure(error, 'The link was not created. Please try again.')
      return `${window.location.origin}/invite#${data.token}`
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['organizations', organization.id] }),
  })

  return (
    <Dialog title={`Invite ${contact.name}`} onClose={onClose}>
      {create.data ? (
        <NewLink link={create.data} role={role} organizationName={organization.name} />
      ) : (
        <form
          className="mt-3"
          onSubmit={(event) => {
            event.preventDefault()
            create.mutate()
          }}
        >
          <p>This link works once, for 7 days. Send it only to {contact.name}: whoever opens it joins as them.</p>
          <label className="mt-4 block font-semibold">
            Role
            <select
              value={role}
              onChange={(event) => setRole(event.target.value as Role)}
              className="field mt-1 block w-full font-normal"
            >
              {roles
                .filter((option) => option !== 'Admin' || organization.role === 'Admin')
                .map((option) => (
                  <option key={option} value={option}>
                    {roleNames[option]}
                  </option>
                ))}
            </select>
          </label>
          {create.isError && (
            <p role="alert" className="mt-3 font-semibold text-danger">
              {create.error.message}
            </p>
          )}
          <Button type="submit" disabled={create.isPending} className="mt-5">
            Create link
          </Button>
        </form>
      )}
      <div className="mt-5 flex justify-end">
        <Button look="secondary" onClick={onClose}>
          Close
        </Button>
      </div>
    </Dialog>
  )
}
