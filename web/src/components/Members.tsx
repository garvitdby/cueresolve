import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useNavigate } from 'react-router'
import { api } from '../api/client'
import { canManageMembers, failure, roleNames, roles, type Member, type Role } from '../api/organizations'
import { ConfirmDialog } from './ConfirmDialog'
import { LoadError } from './LoadError'

type Change = { member: Member; role: Role } | { member: Member; role: null }

export function Members({ organizationId, role }: { organizationId: string; role: Role }) {
  const [change, setChange] = useState<Change>()
  const { data, isError, refetch } = useQuery({
    queryKey: ['organizations', organizationId, 'members'],
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/members', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load the members')
      return data
    },
  })
  const isManager = canManageMembers(role)

  return (
    <section aria-labelledby="members">
      <h2 id="members" className="text-xl font-bold">
        Members
      </h2>
      {isError && <LoadError message="The members did not load." onRetry={refetch} />}
      {!data && !isError && <p role="status">Loading members…</p>}
      {data && (
        <ul className="mt-3 divide-y divide-line border-y border-line">
          {data.map((member) => (
            <li key={member.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 py-3">
              <div className="min-w-0 flex-1 basis-52">
                <p className="font-semibold break-words">
                  {member.name}
                  {member.isYou && <span className="font-normal text-ink-soft"> (you)</span>}
                </p>
                {member.email && <p className="break-words text-ink-soft">{member.email}</p>}
              </div>
              {isManager ? (
                <select
                  aria-label={`Role of ${member.name}`}
                  value={member.role}
                  onChange={(event) => setChange({ member, role: event.target.value as Role })}
                  className="field"
                >
                  {roles.map((option) => (
                    <option key={option} value={option}>
                      {roleNames[option]}
                    </option>
                  ))}
                </select>
              ) : (
                <span>{roleNames[member.role]}</span>
              )}
              {(isManager || member.isYou) && (
                <button
                  type="button"
                  aria-label={member.isYou ? 'Leave this organization' : `Remove ${member.name}`}
                  onClick={() => setChange({ member, role: null })}
                  className="min-h-11 min-w-16 font-semibold text-danger underline underline-offset-4"
                >
                  {member.isYou ? 'Leave' : 'Remove'}
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
      {change && (
        <ConfirmChange organizationId={organizationId} change={change} onClose={() => setChange(undefined)} />
      )}
    </section>
  )
}

function ConfirmChange({ organizationId, change, onClose }: { organizationId: string; change: Change; onClose: () => void }) {
  const { member, role } = change
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const isLeaving = member.isYou && role === null

  const save = useMutation({
    mutationFn: async () => {
      const path = { organizationId, memberId: member.id }
      const { response, error } = role
        ? await api.PATCH('/api/orgs/{organizationId}/members/{memberId}', { params: { path }, body: { role } })
        : isLeaving
          ? await api.DELETE('/api/orgs/{organizationId}/members/me', { params: { path: { organizationId } } })
          : await api.DELETE('/api/orgs/{organizationId}/members/{memberId}', { params: { path } })
      if (!response.ok) throw failure(error, 'That did not work. Reload the page and try again.')
    },
    onSuccess: async () => {
      if (isLeaving) navigate('/')
      await queryClient.invalidateQueries({ queryKey: ['organizations'] })
      onClose()
    },
  })

  const dialog = { isPending: save.isPending, error: save.error?.message, onConfirm: () => save.mutate(), onClose }
  if (role) {
    return (
      <ConfirmDialog {...dialog} title={`Make ${member.isYou ? 'yourself' : member.name} ${roleNames[role]}?`} action="Change role">
        <p>
          The new access applies at once. Active invite links {member.isYou ? 'you' : 'they'} created will stop working.
        </p>
      </ConfirmDialog>
    )
  }
  return isLeaving ? (
    <ConfirmDialog {...dialog} title="Leave this organization?" action="Leave" isDanger>
      <p>You will need a new invite to come back. Active invite links you created will stop working.</p>
    </ConfirmDialog>
  ) : (
    <ConfirmDialog {...dialog} title={`Remove ${member.name}?`} action="Remove" isDanger>
      <p>
        They lose access at once. All active invite links will stop working, so that they cannot rejoin with one. Create
        new links for anyone still joining.
      </p>
    </ConfirmDialog>
  )
}
