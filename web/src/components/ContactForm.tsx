import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { api } from '../api/client'
import { phoneKey, type Contact } from '../api/contacts'
import { failure } from '../api/organizations'
import { Button } from './Button'
import { ConfirmDialog } from './ConfirmDialog'
import { Dialog } from './Dialog'

interface Props {
  organizationId: string
  /** Left out when adding someone. */
  contact?: Contact
  contacts: Contact[]
  onClose: () => void
}

export function ContactForm({ organizationId, contact, contacts, onClose }: Props) {
  const [name, setName] = useState(contact?.name ?? '')
  const [phone, setPhone] = useState(contact?.phone ?? '')
  const [email, setEmail] = useState(contact?.email ?? '')
  const [tags, setTags] = useState(contact?.tags.join(', ') ?? '')
  const [note, setNote] = useState(contact?.note ?? '')
  const [next, setNext] = useState<'merge' | 'delete'>()
  const queryClient = useQueryClient()

  const save = useMutation({
    mutationFn: async () => {
      const body = { name, phone, email, tags: tags.split(','), note }
      const { response, error } = contact
        ? await api.PUT('/api/orgs/{organizationId}/contacts/{contactId}', {
            params: { path: { organizationId, contactId: contact.id } },
            body,
          })
        : await api.POST('/api/orgs/{organizationId}/contacts', { params: { path: { organizationId } }, body })
      if (!response.ok) throw failure(error, 'The contact was not saved. Please try again.')
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
      onClose()
    },
  })

  if (contact && next === 'delete') return <DeleteContact {...{ organizationId, contact, onClose }} />
  if (contact && next === 'merge') return <MergeContact {...{ organizationId, contact, contacts, onClose }} />

  const typedPhone = phoneKey(phone)
  const typedEmail = email.trim().toLowerCase()
  const same = contacts.find(
    (other) =>
      other.id !== contact?.id &&
      ((typedPhone.length === 10 && !!other.phone && phoneKey(other.phone) === typedPhone) ||
        (typedEmail !== '' && other.email === typedEmail)),
  )

  return (
    <Dialog title={contact ? `Edit ${contact.name}` : 'Add contact'} onClose={onClose}>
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
            maxLength={200}
            autoComplete="off"
            className="field mt-1 w-full font-normal"
          />
        </label>
        <label className="font-semibold">
          Phone
          <input
            type="tel"
            value={phone}
            onChange={(event) => setPhone(event.target.value)}
            autoComplete="off"
            className="field mt-1 w-full font-normal"
          />
        </label>
        <label className="font-semibold">
          Email
          <input
            type="email"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
            maxLength={256}
            autoComplete="off"
            className="field mt-1 w-full font-normal"
          />
        </label>
        {same && (
          <p role="status" className="border-l-8 border-tape-yellow pl-3">
            {same.name} already has this {same.email === typedEmail && typedEmail ? 'email' : 'phone number'}. You can still save.
          </p>
        )}
        <label className="font-semibold">
          Tags
          <input
            value={tags}
            onChange={(event) => setTags(event.target.value)}
            placeholder="actor, lights"
            autoComplete="off"
            className="field mt-1 w-full font-normal"
          />
        </label>
        <div>
          <label htmlFor="contact-note" className="font-semibold">
            Private note
          </label>
          <textarea
            id="contact-note"
            aria-describedby="contact-note-help"
            value={note}
            onChange={(event) => setNote(event.target.value)}
            maxLength={2000}
            rows={3}
            className="field mt-1 w-full py-2"
          />
          <p id="contact-note-help" className="text-ink-soft">
            Seen by admins, production managers and stage managers only.
          </p>
        </div>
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
      {contact && (
        <div className="mt-5 flex flex-wrap gap-x-6 border-t border-line pt-3">
          {contacts.length > 1 && (
            <button
              type="button"
              onClick={() => setNext('merge')}
              className="min-h-11 font-semibold text-cue underline underline-offset-4"
            >
              Merge a duplicate
            </button>
          )}
          {contact.isMember ? (
            <p className="py-2 text-ink-soft">To delete a member, remove them under People first.</p>
          ) : (
            <button
              type="button"
              onClick={() => setNext('delete')}
              className="min-h-11 font-semibold text-danger underline underline-offset-4"
            >
              Delete contact
            </button>
          )}
        </div>
      )}
    </Dialog>
  )
}

function DeleteContact({ organizationId, contact, onClose }: { organizationId: string; contact: Contact; onClose: () => void }) {
  const queryClient = useQueryClient()
  const remove = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.DELETE('/api/orgs/{organizationId}/contacts/{contactId}', {
        params: { path: { organizationId, contactId: contact.id } },
      })
      if (!response.ok) throw failure(error, 'The contact was not deleted. Please try again.')
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
      onClose()
    },
  })
  return (
    <ConfirmDialog
      title={`Delete ${contact.name}?`}
      action="Delete"
      isDanger
      isPending={remove.isPending}
      error={remove.error?.message}
      onConfirm={() => remove.mutate()}
      onClose={onClose}
    >
      <p>Their details and note are deleted for good. They are also taken out of every production
        team and event, also out of the attendance in past reports, their unavailable dates are deleted, and any
        invite link made for them stops working. Their tasks stay, with nobody assigned.</p>
    </ConfirmDialog>
  )
}

function MergeContact({ organizationId, contact, contacts, onClose }: Required<Props>) {
  const [duplicateId, setDuplicateId] = useState('')
  const [isMissing, setIsMissing] = useState(false)
  const queryClient = useQueryClient()
  const merge = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.POST('/api/orgs/{organizationId}/contacts/{contactId}/merge', {
        params: { path: { organizationId, contactId: contact.id } },
        body: { duplicateId },
      })
      if (!response.ok) throw failure(error, 'The contacts were not merged. Please try again.')
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
      onClose()
    },
  })
  // Two members have two logins, which cannot become one.
  const options = contacts.filter((other) => other.id !== contact.id && !(other.isMember && contact.isMember))

  return (
    <ConfirmDialog
      title={`Merge a duplicate into ${contact.name}`}
      action="Merge"
      isPending={merge.isPending}
      error={isMissing ? 'Choose the duplicate first.' : merge.error?.message}
      onConfirm={() => {
        setIsMissing(!duplicateId)
        if (duplicateId) merge.mutate()
      }}
      onClose={onClose}
    >
      <label className="font-semibold">
        Which contact is the same person?
        <select
          value={duplicateId}
          onChange={(event) => {
            setDuplicateId(event.target.value)
            setIsMissing(false)
          }}
          className="field mt-1 w-full font-normal"
        >
          <option value="">Choose…</option>
          {options.map((other) => (
            <option key={other.id} value={other.id}>
              {[other.name, other.phone ?? other.email, other.isMember && 'member'].filter(Boolean).join(', ')}
            </option>
          ))}
        </select>
      </label>
      <p className="mt-3">
        The details of {contact.name} are kept, and blanks are filled from the duplicate. The duplicate is then deleted. This
        cannot be undone.
      </p>
    </ConfirmDialog>
  )
}
