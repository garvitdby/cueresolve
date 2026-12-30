import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useOutletContext } from 'react-router'
import { api } from '../api/client'
import { contactsKey, formatPhone, useContacts, type Contact } from '../api/contacts'
import { canManageContacts, canViewContacts } from '../api/organizations'
import { Button } from '../components/Button'
import { ContactForm } from '../components/ContactForm'
import { InviteContact } from '../components/InviteContact'
import { LoadError } from '../components/LoadError'
import type { CurrentOrganization } from './Organization'

export function Contacts() {
  const organization = useOutletContext<CurrentOrganization>()
  return canViewContacts(organization.role) ? (
    <ContactList organization={organization} />
  ) : (
    <OwnContact organizationId={organization.id} />
  )
}

function ContactList({ organization }: { organization: CurrentOrganization }) {
  const { data, isError, refetch } = useContacts(organization.id)
  const [search, setSearch] = useState('')
  const [tag, setTag] = useState('')
  const [open, setOpen] = useState<{ kind: 'new' } | { kind: 'edit' | 'invite'; contact: Contact }>()
  const isManager = canManageContacts(organization.role)

  if (isError && !data) return <LoadError message="The contacts did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading contacts…</p>

  const tags = [...new Set(data.flatMap((contact) => contact.tags))].sort()
  const words = search.toLowerCase().split(/\s+/).filter(Boolean)
  const shown = data.filter((contact) => {
    const text = [contact.name, contact.phone, contact.email, ...contact.tags].join(' ').toLowerCase()
    return words.every((word) => text.includes(word)) && (!tag || contact.tags.includes(tag))
  })

  return (
    <section aria-labelledby="contacts">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 id="contacts" className="text-xl font-bold">
          Contacts
        </h2>
        {isManager && (
          <div className="flex flex-wrap gap-3">
            <Link
              to="import"
              className="inline-flex min-h-11 items-center rounded border border-ink-soft bg-sheet px-4 font-semibold"
            >
              Import CSV
            </Link>
            <Button onClick={() => setOpen({ kind: 'new' })}>Add contact</Button>
          </div>
        )}
      </div>
      <div className="mt-5 flex flex-wrap gap-3">
        <input
          type="search"
          aria-label="Search contacts"
          placeholder="Search name, phone or email"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
          className="field min-w-0 flex-1 basis-60"
        />
        {tags.length > 0 && (
          <select aria-label="Tag" value={tag} onChange={(event) => setTag(event.target.value)} className="field max-w-full">
            <option value="">All tags</option>
            {tags.map((option) => (
              <option key={option}>{option}</option>
            ))}
          </select>
        )}
      </div>
      <p role="status" className="mt-3 text-ink-soft">
        {shown.length === data.length ? `${data.length} in total` : `${shown.length} of ${data.length}`}
      </p>
      <ul className="mt-2 divide-y divide-line border-y border-line">
        {shown.map((contact) => (
          <li key={contact.id} className="flex flex-wrap items-start gap-x-4 gap-y-1 py-3">
            <div className="min-w-0 flex-1 basis-60">
              <p className="font-semibold break-words">
                {contact.name}{' '}
                {contact.isMember && <span className="ml-1 text-sm font-semibold text-tape-green">Member</span>}
              </p>
              <ContactLinks phone={contact.phone} email={contact.email} />
              {contact.tags.length > 0 && <p className="break-words text-ink-soft">{contact.tags.join(', ')}</p>}
              {contact.note && <p className="mt-1 break-words whitespace-pre-line">{contact.note}</p>}
            </div>
            {isManager && (
              <div className="flex gap-4">
                {!contact.isMember && (
                  <RowButton label={`Invite ${contact.name}`} onClick={() => setOpen({ kind: 'invite', contact })}>
                    Invite
                  </RowButton>
                )}
                <RowButton label={`Edit ${contact.name}`} onClick={() => setOpen({ kind: 'edit', contact })}>
                  Edit
                </RowButton>
              </div>
            )}
          </li>
        ))}
      </ul>
      {open?.kind === 'invite' && (
        <InviteContact organization={organization} contact={open.contact} onClose={() => setOpen(undefined)} />
      )}
      {(open?.kind === 'new' || open?.kind === 'edit') && (
        <ContactForm
          organizationId={organization.id}
          contact={open.kind === 'edit' ? open.contact : undefined}
          contacts={data}
          onClose={() => setOpen(undefined)}
        />
      )}
    </section>
  )
}

function RowButton({ label, children, onClick }: { label: string; children: string; onClick: () => void }) {
  return (
    <button
      type="button"
      aria-label={label}
      onClick={onClick}
      className="min-h-11 min-w-11 font-semibold text-cue underline underline-offset-4"
    >
      {children}
    </button>
  )
}

function ContactLinks({ phone, email }: { phone?: string | null; email?: string | null }) {
  const link = 'inline-flex min-h-11 items-center text-cue underline underline-offset-4 sm:min-h-8'
  return (
    <div className="flex flex-wrap gap-x-4">
      {phone && (
        <a href={`tel:${phone}`} className={`${link} tabular-nums`}>
          {formatPhone(phone)}
        </a>
      )}
      {phone?.startsWith('+') && (
        <a href={`https://wa.me/${phone.slice(1)}`} target="_blank" rel="noreferrer" className={link}>
          WhatsApp
        </a>
      )}
      {email && (
        <a href={`mailto:${email}`} className={link}>
          <span className="min-w-0 break-all">{email}</span>
        </a>
      )}
    </div>
  )
}

function OwnContact({ organizationId }: { organizationId: string }) {
  const { data, isError, refetch } = useQuery({
    queryKey: [...contactsKey(organizationId), 'me'],
    queryFn: async () => {
      const { data, response } = await api.GET('/api/orgs/{organizationId}/contacts/me', {
        params: { path: { organizationId } },
      })
      if (response.status === 404) return null
      if (!data) throw new Error('Could not load your details')
      return data
    },
  })

  if (isError) return <LoadError message="Your details did not load." onRetry={refetch} />
  if (data === undefined) return <p role="status">Loading your details…</p>
  return (
    <section aria-labelledby="own-contact">
      <h2 id="own-contact" className="text-xl font-bold">
        Your contact details
      </h2>
      {data ? (
        <dl className="mt-3 grid grid-cols-[auto_1fr] gap-x-6 gap-y-2">
          {[
            ['Name', data.name],
            ['Phone', data.phone && formatPhone(data.phone)],
            ['Email', data.email],
            ['Tags', data.tags.join(', ')],
          ].map(([label, value]) => (
            <div key={label} className="col-span-2 grid grid-cols-subgrid">
              <dt className="text-ink-soft">{label}</dt>
              <dd className="min-w-0 break-words">{value || 'Not recorded'}</dd>
            </div>
          ))}
        </dl>
      ) : (
        <p className="mt-3">Nothing is recorded about you yet.</p>
      )}
      <p className="mt-5 text-ink-soft">
        Admins, production managers and stage managers can see these. Ask an admin or production manager to correct them.
      </p>
    </section>
  )
}
