import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link, useOutletContext } from 'react-router'
import { api } from '../api/client'
import { formatPhone } from '../api/contacts'
import { canManageContacts, failure } from '../api/organizations'
import { readCsvFile } from '../api/readCsvFile'
import type { components } from '../api/schema'
import { Button } from '../components/Button'
import type { CurrentOrganization } from './Organization'

type Row = components['schemas']['ImportRow']

// The marker at the start tells Excel the file is UTF-8, so Hindi survives.
const template = `data:text/csv;charset=utf-8,${encodeURIComponent('\uFEFFName,Phone,Email,Tags,Notes\r\n')}`

const groups = [
  { status: 'Problem', title: 'Has a problem, will not be imported', mark: 'border-tape-pink' },
  { status: 'Skipped', title: 'Skipped, already known', mark: 'border-tape-yellow' },
  { status: 'New', title: 'New', mark: 'border-tape-green' },
] as const

const people = (count: number) => `${count} ${count === 1 ? 'contact' : 'contacts'}`

export function ImportContacts() {
  const { id: organizationId, role } = useOutletContext<CurrentOrganization>()
  const queryClient = useQueryClient()
  const params = { path: { organizationId } }

  const preview = useMutation({
    mutationFn: async (file: File) => {
      const csv = await readCsvFile(file)
      const { data, error } = await api.POST('/api/orgs/{organizationId}/contacts/import/preview', { params, body: { csv } })
      if (!data) throw failure(error, 'The file could not be checked. Please try again.')
      return { csv, fileName: file.name, ...data }
    },
  })
  const save = useMutation({
    mutationFn: async (csv: string) => {
      const { data, error } = await api.POST('/api/orgs/{organizationId}/contacts/import', { params, body: { csv } })
      if (!data) throw failure(error, 'The contacts were not imported. Please try again.')
      return data.imported
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] }),
  })

  const back = (
    <Link to=".." relative="path" className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
      Back to contacts
    </Link>
  )
  if (!canManageContacts(role)) return <p>Only admins and production managers can import contacts. {back}</p>
  if (save.isSuccess) {
    return (
      <div role="status">
        <h2 className="text-xl font-bold">{people(save.data)} imported</h2>
        {back}
      </div>
    )
  }

  const file = preview.data
  const count = file?.rows.filter((row) => row.status === 'New').length ?? 0
  return (
    <section aria-labelledby="import">
      {back}
      <h2 id="import" className="mt-2 text-xl font-bold">
        Import contacts from a spreadsheet
      </h2>
      <p className="mt-2 max-w-prose">
        Save your sheet as CSV. The first row must hold headings, and only <b>Name</b> is required. Phone, Email, Tags and Notes
        are read too. You can check everything before it is saved.
      </p>
      <p className="max-w-prose text-ink-soft">
        In Excel, choose “CSV UTF-8” so that Hindi names are kept. Or{' '}
        <a href={template} download="cueresolve-contacts.csv" className="text-cue underline underline-offset-4">
          download an empty template
        </a>
        .
      </p>
      <label className="mt-5 block font-semibold">
        CSV file
        <input
          type="file"
          accept=".csv,text/csv"
          disabled={preview.isPending || save.isPending}
          onChange={(event) => {
            const chosen = event.target.files?.[0]
            // Cleared so that choosing the same file again, after correcting it, still counts as a change.
            event.target.value = ''
            save.reset()
            if (chosen) preview.mutate(chosen)
          }}
          className="mt-1 block w-full font-normal file:mr-4 file:min-h-11 file:rounded file:border file:border-ink-soft file:bg-sheet file:px-4 file:font-semibold"
        />
      </label>
      {preview.isPending && (
        <p role="status" className="mt-4">
          Checking the file…
        </p>
      )}
      {preview.isError && (
        <p role="alert" className="mt-4 font-semibold text-danger">
          {preview.error.message}
        </p>
      )}
      {file && (
        <div className="mt-8">
          <h3 className="text-lg font-bold break-words">{file.fileName}</h3>
          <p role="status">
            {groups
              .map(({ status }) => `${file.rows.filter((row) => row.status === status).length} ${labels[status]}`)
              .reverse()
              .join(', ')}
            .
          </p>
          {file.ignoredColumns.length > 0 && (
            <p className="break-words text-ink-soft">Columns not used: {file.ignoredColumns.join(', ')}.</p>
          )}
          <div className="mt-4">
            {count > 0 ? (
              <Button onClick={() => save.mutate(file.csv)} disabled={save.isPending}>
                Import {people(count)}
              </Button>
            ) : (
              <p className="font-semibold">There is nothing new to import.</p>
            )}
            {save.isError && (
              <p role="alert" className="mt-3 font-semibold text-danger">
                {save.error.message}
              </p>
            )}
          </div>
          {groups.map(({ status, title, mark }) => {
            const rows = file.rows.filter((row) => row.status === status)
            return (
              rows.length > 0 && (
                <div key={status} className={`mt-6 border-l-8 pl-4 ${mark}`}>
                  <h4 className="font-bold">
                    {title} ({rows.length})
                  </h4>
                  <ul className="divide-y divide-line">
                    {rows.map((row) => (
                      <RowDetails key={row.line} row={row} />
                    ))}
                  </ul>
                </div>
              )
            )
          })}
        </div>
      )}
    </section>
  )
}

const labels = { New: 'new', Skipped: 'skipped', Problem: 'with a problem' }

function RowDetails({ row }: { row: Row }) {
  const details = [row.phone && formatPhone(row.phone), row.email, row.tags.join(', ')].filter(Boolean).join(' · ')
  return (
    <li className="py-2 break-words">
      <span className="font-semibold">{row.name || 'No name'}</span> <span className="text-ink-soft">line {row.line}</span>
      {details && <p>{details}</p>}
      {row.reason && <p className="text-ink-soft">{row.reason}</p>}
    </li>
  )
}
