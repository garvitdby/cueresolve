import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { api } from '../api/client'
import { useContacts, type Contact } from '../api/contacts'
import { failure } from '../api/organizations'
import { departmentNames, departments, type Department, type TeamEntry } from '../api/productions'
import { Button } from './Button'
import { ConfirmDialog } from './ConfirmDialog'
import { Dialog } from './Dialog'
import { LoadError } from './LoadError'

interface Props {
  organizationId: string
  productionId: string
  onClose: () => void
}

const maxShown = 50

/** Stays open after each person, because a team is usually entered in one go. */
export function AddToTeam({ organizationId, productionId, onClose }: Props) {
  const contacts = useContacts(organizationId)
  const [search, setSearch] = useState('')
  const [contact, setContact] = useState<Contact>()
  const [department, setDepartment] = useState<Department>('Cast')
  const [jobTitle, setJobTitle] = useState('')
  const [message, setMessage] = useState<{ text: string; isError: boolean }>()
  const queryClient = useQueryClient()

  const add = useMutation({
    mutationFn: async (person: Contact) => {
      const { response, error } = await api.POST('/api/orgs/{organizationId}/productions/{productionId}/team', {
        params: { path: { organizationId, productionId } },
        body: { contactId: person.id, department, jobTitle },
      })
      if (!response.ok) throw failure(error, 'They were not added. Please try again.')
    },
    onSuccess: async (_, person) => {
      setMessage({ text: `Added ${person.name} to ${departmentNames[department]}.`, isError: false })
      setContact(undefined)
      setSearch('')
      setJobTitle('')
      await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
    },
    onError: (error) => setMessage({ text: error.message, isError: true }),
  })

  const words = search.toLowerCase().split(/\s+/).filter(Boolean)
  const matches = (contacts.data ?? []).filter(({ name, tags }) => {
    const text = [name, ...tags].join(' ').toLowerCase()
    return words.every((word) => text.includes(word))
  })

  return (
    <Dialog title="Add to team" onClose={onClose}>
      {contacts.isError && <LoadError message="The contacts did not load." onRetry={contacts.refetch} />}
      <form
        className="mt-4 grid gap-4"
        onSubmit={(event) => {
          event.preventDefault()
          if (contact) add.mutate(contact)
          else setMessage({ text: 'Choose a person first.', isError: true })
        }}
      >
        <DepartmentField value={department} onChange={setDepartment} />
        <div>
          <label className="font-semibold">
            Find a person
            <input
              type="search"
              value={search}
              onChange={(event) => setSearch(event.target.value)}
              // Enter would otherwise add whoever is chosen.
              onKeyDown={(event) => event.key === 'Enter' && event.preventDefault()}
              placeholder="Name or tag"
              autoComplete="off"
              className="field mt-1 w-full font-normal"
            />
          </label>
          <fieldset className="mt-2 max-h-52 overflow-y-auto rounded border border-line">
            <legend className="sr-only">Person</legend>
            {matches.slice(0, maxShown).map((option) => (
              <label key={option.id} className="flex min-h-11 items-center gap-3 px-3 has-checked:bg-floor">
                <input
                  type="radio"
                  name="person"
                  checked={contact?.id === option.id}
                  onChange={() => {
                    setContact(option)
                    setMessage(undefined)
                  }}
                  className="size-5 shrink-0"
                />
                <span className="min-w-0 py-1 break-words">
                  {option.name}
                  {option.tags.length > 0 && <span className="text-ink-soft"> ({option.tags.join(', ')})</span>}
                </span>
              </label>
            ))}
            {matches.length === 0 && (
              <p className="p-3 text-ink-soft">
                {contacts.data ? 'Nobody matches. People must be in Contacts first.' : 'Loading contacts…'}
              </p>
            )}
            {matches.length > maxShown && (
              <p className="p-3 text-ink-soft">Showing {maxShown} of {matches.length}. Search to narrow the list.</p>
            )}
          </fieldset>
          {contact && <p className="mt-2 break-words">Chosen: {contact.name}</p>}
        </div>
        <JobTitleField value={jobTitle} onChange={setJobTitle} />
        <p
          role={message?.isError ? 'alert' : 'status'}
          className={`font-semibold break-words empty:hidden ${message?.isError ? 'text-danger' : 'text-tape-green'}`}
        >
          {message?.text}
        </p>
        <div className="flex flex-wrap justify-end gap-3">
          <Button look="secondary" onClick={onClose}>
            Done
          </Button>
          <Button type="submit" disabled={add.isPending}>
            Add
          </Button>
        </div>
      </form>
    </Dialog>
  )
}

export function EditTeamEntry({ organizationId, productionId, entry, onClose }: Props & { entry: TeamEntry }) {
  const [department, setDepartment] = useState(entry.department)
  const [jobTitle, setJobTitle] = useState(entry.jobTitle ?? '')
  const [isRemoving, setIsRemoving] = useState(false)
  const queryClient = useQueryClient()
  const path = { organizationId, productionId, entryId: entry.id }
  const onSuccess = async () => {
    await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
    onClose()
  }

  const save = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.PUT('/api/orgs/{organizationId}/productions/{productionId}/team/{entryId}', {
        params: { path },
        body: { department, jobTitle },
      })
      if (!response.ok) throw failure(error, 'The change was not saved. Please try again.')
    },
    onSuccess,
  })
  const remove = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.DELETE('/api/orgs/{organizationId}/productions/{productionId}/team/{entryId}', {
        params: { path },
      })
      if (!response.ok) throw failure(error, 'They were not removed. Please try again.')
    },
    onSuccess,
  })

  if (isRemoving) {
    return (
      <ConfirmDialog
        title={`Remove ${entry.name}?`}
        action="Remove"
        isDanger
        isPending={remove.isPending}
        error={remove.error?.message}
        onConfirm={() => remove.mutate()}
        onClose={onClose}
      >
        <p>
          They are taken out of {departmentNames[entry.department]} in this production. They stay in your contacts and in any
          other department.
        </p>
        <p className="mt-3">
          If this is their only place in the production, they are also taken off its upcoming events and the parts they play, and
          their unfinished tasks have nobody assigned. Adding them back does not undo that. To move them, change the department instead.
        </p>
      </ConfirmDialog>
    )
  }

  return (
    <Dialog title={`Edit ${entry.name}`} onClose={onClose}>
      <form
        className="mt-4 grid gap-4"
        onSubmit={(event) => {
          event.preventDefault()
          save.mutate()
        }}
      >
        <DepartmentField value={department} onChange={setDepartment} />
        <JobTitleField value={jobTitle} onChange={setJobTitle} />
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
      <div className="mt-5 border-t border-line pt-3">
        <button
          type="button"
          onClick={() => setIsRemoving(true)}
          className="min-h-11 font-semibold text-danger underline underline-offset-4"
        >
          Remove from team
        </button>
      </div>
    </Dialog>
  )
}

export function DepartmentField({ value, onChange }: { value: Department; onChange: (value: Department) => void }) {
  return (
    <label className="font-semibold">
      Department
      <select
        value={value}
        onChange={(event) => onChange(event.target.value as Department)}
        className="field mt-1 w-full font-normal"
      >
        {departments.map((option) => (
          <option key={option} value={option}>
            {departmentNames[option]}
          </option>
        ))}
      </select>
    </label>
  )
}

function JobTitleField({ value, onChange }: { value: string; onChange: (value: string) => void }) {
  return (
    <label className="font-semibold">
      Job title (optional)
      <input
        value={value}
        onChange={(event) => onChange(event.target.value)}
        maxLength={100}
        placeholder="Lighting designer"
        autoComplete="off"
        className="field mt-1 w-full font-normal"
      />
    </label>
  )
}
