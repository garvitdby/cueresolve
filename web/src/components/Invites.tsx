import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { api } from '../api/client'
import { failure, roleNames, roles, type Role } from '../api/organizations'
import { Button } from './Button'
import { LoadError } from './LoadError'

interface Props {
  organizationId: string
  organizationName: string
  role: Role
}

const formatDate = (date: string) =>
  new Date(date).toLocaleString('en-IN', { day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit' })

export function Invites({ organizationId, organizationName, role }: Props) {
  const queryKey = ['organizations', organizationId, 'invites']
  const queryClient = useQueryClient()
  const { data, isError, refetch } = useQuery({
    queryKey,
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/invites', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load the invites')
      return data
    },
  })
  const revoke = useMutation({
    mutationFn: async (inviteId: string) => {
      const { response } = await api.DELETE('/api/orgs/{organizationId}/invites/{inviteId}', {
        params: { path: { organizationId, inviteId } },
      })
      if (!response.ok) throw new Error('The link was not revoked. Please try again.')
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey }),
  })

  return (
    <section aria-labelledby="invites">
      <h2 id="invites" className="text-xl font-bold">
        Invite people
      </h2>
      <CreateInvite
        organizationId={organizationId}
        organizationName={organizationName}
        role={role}
        activeIds={data?.map((invite) => invite.id) ?? []}
        onCreated={() => queryClient.invalidateQueries({ queryKey })}
      />

      <h3 className="mt-8 font-bold">Active links</h3>
      {isError && <LoadError message="The links did not load." onRetry={refetch} />}
      {!data && !isError && <p role="status">Loading links…</p>}
      {data?.length === 0 && <p className="mt-2 text-ink-soft">No active links.</p>}
      {data && data.length > 0 && (
        <ul className="mt-2 divide-y divide-line border-y border-line">
          {data.map((invite) => (
            <li key={invite.id} className="flex items-center justify-between gap-4 py-3">
              <div className="min-w-0">
                <p className="font-semibold">{roleNames[invite.role]}</p>
                <p className="break-words text-ink-soft">
                  Used {invite.useCount} of {invite.maxUses}. Expires {formatDate(invite.expiresAt)}. Created by{' '}
                  {invite.createdBy}.
                </p>
              </div>
              <button
                type="button"
                aria-label={`Revoke the ${roleNames[invite.role]} link that expires ${formatDate(invite.expiresAt)}`}
                onClick={() => revoke.mutate(invite.id)}
                disabled={revoke.isPending}
                className="min-h-11 shrink-0 font-semibold text-danger underline underline-offset-4"
              >
                Revoke
              </button>
            </li>
          ))}
        </ul>
      )}
      {revoke.isError && (
        <p role="alert" className="mt-2 font-semibold text-danger">
          {revoke.error.message}
        </p>
      )}
    </section>
  )
}

interface CreateProps extends Props {
  activeIds: string[]
  onCreated: () => Promise<void>
}

function CreateInvite({ organizationId, organizationName, role, activeIds, onCreated }: CreateProps) {
  const [invited, setInvited] = useState<Role>('Cast')
  const [days, setDays] = useState(7)
  const [uses, setUses] = useState('25')
  const isAdminLink = invited === 'Admin'
  const create = useMutation({
    mutationFn: async () => {
      const { data, error } = await api.POST('/api/orgs/{organizationId}/invites', {
        params: { path: { organizationId } },
        body: { role: invited, expiresInDays: days, maxUses: isAdminLink ? 1 : Number(uses) },
      })
      if (!data) throw failure(error, 'The link was not created. Please try again.')
      return { id: data.id, link: `${window.location.origin}/invite#${data.token}`, role: invited }
    },
    // Waits for the list, because the new link is only shown while it is active.
    onSuccess: onCreated,
  })

  return (
    <>
      <form
        className="mt-3 flex flex-wrap items-end gap-4"
        onSubmit={(event) => {
          event.preventDefault()
          create.mutate()
        }}
      >
        <label className="font-semibold">
          Role
          <select value={invited} onChange={(event) => setInvited(event.target.value as Role)} className="field mt-1 block font-normal">
            {roles
              .filter((option) => option !== 'Admin' || role === 'Admin')
              .map((option) => (
                <option key={option} value={option}>
                  {roleNames[option]}
                </option>
              ))}
          </select>
        </label>
        <label className="font-semibold">
          Expires after
          <select value={days} onChange={(event) => setDays(Number(event.target.value))} className="field mt-1 block font-normal">
            <option value={1}>1 day</option>
            <option value={7}>7 days</option>
            <option value={30}>30 days</option>
          </select>
        </label>
        <label className="font-semibold">
          How many people
          <input
            type="number"
            min={1}
            max={100}
            required
            value={isAdminLink ? '1' : uses}
            disabled={isAdminLink}
            onChange={(event) => setUses(event.target.value)}
            className="field mt-1 block w-28 font-normal disabled:opacity-60"
          />
        </label>
        <Button type="submit" disabled={create.isPending}>
          Create link
        </Button>
      </form>
      {isAdminLink && <p className="mt-2 text-ink-soft">An admin link works for one person, because it gives full control.</p>}
      {create.isError && (
        <p role="alert" className="mt-2 font-semibold text-danger">
          {create.error.message}
        </p>
      )}
      {create.data && activeIds.includes(create.data.id) && (
        <NewLink key={create.data.link} link={create.data.link} role={create.data.role} organizationName={organizationName} />
      )}
    </>
  )
}

function NewLink({ link, role, organizationName }: { link: string; role: Role; organizationName: string }) {
  const [copied, setCopied] = useState<'yes' | 'failed'>()
  const message = `Join ${organizationName} on CueResolve as ${roleNames[role]}: ${link}`

  return (
    <div className="mt-5 border-l-8 border-tape-green bg-sheet p-4">
      <label className="font-semibold">
        New {roleNames[role]} link
        <input readOnly value={link} onFocus={(event) => event.target.select()} className="field mt-1 w-full font-normal" />
      </label>
      <p className="mt-2 text-ink-soft">Copy it now. For safety, it is not shown again.</p>
      <div className="mt-3 flex flex-wrap items-center gap-3">
        <Button
          onClick={() =>
            navigator.clipboard.writeText(link).then(
              () => setCopied('yes'),
              () => setCopied('failed'),
            )
          }
        >
          Copy link
        </Button>
        <a
          href={`https://wa.me/?text=${encodeURIComponent(message)}`}
          target="_blank"
          rel="noreferrer"
          className="inline-flex min-h-11 items-center rounded border border-ink-soft px-4 font-semibold"
        >
          Share on WhatsApp
        </a>
        <span role="status">
          {copied === 'yes' && 'Copied'}
          {copied === 'failed' && 'Select the link above and copy it by hand.'}
        </span>
      </div>
    </div>
  )
}
