import { useMutation, useQueryClient } from '@tanstack/react-query'
import type { ReactNode } from 'react'
import { Link } from 'react-router'
import { failure } from '../api/organizations'
import { readCsvFile } from '../api/readCsvFile'
import { Button } from './Button'

export interface ImportRow {
  line: number
  name: string
  details: string
  /** Shown when others will be able to read it. */
  note?: string | null
  status: (typeof groups)[number]['status']
  reason: string | null
}

interface Props {
  organizationId: string
  title: string
  /** What to call the way back. */
  back: string
  /** Why this person cannot import, if so. */
  refusal?: string | false
  /** Such as "3 contacts". */
  count: (number: number) => string
  /** For the empty template. */
  headings: string
  fileName: string
  preview: (csv: string) => Promise<{ data?: { rows: ImportRow[]; ignoredColumns: string[] }; error?: unknown }>
  save: (csv: string) => Promise<{ data?: { imported: number }; error?: unknown }>
  /** Which headings are read. */
  children: ReactNode
}

// The marker at the start tells Excel the file is UTF-8, so Hindi survives.
const templateUrl = (headings: string) => `data:text/csv;charset=utf-8,${encodeURIComponent(`\uFEFF${headings}\r\n`)}`

const groups = [
  { status: 'Problem', title: 'Has a problem, will not be imported', mark: 'border-tape-pink' },
  { status: 'Skipped', title: 'Skipped, already known', mark: 'border-tape-yellow' },
  { status: 'New', title: 'New', mark: 'border-tape-green' },
] as const
const labels = { New: 'new', Skipped: 'skipped', Problem: 'with a problem' }

/** Checks a spreadsheet, shows every row, and imports what is new. */
export function CsvImport({ organizationId, title, back, refusal, count, headings, fileName, children, ...requests }: Props) {
  const queryClient = useQueryClient()
  const preview = useMutation({
    mutationFn: async (file: File) => {
      const csv = await readCsvFile(file)
      const { data, error } = await requests.preview(csv)
      if (!data) throw failure(error, 'The file could not be checked. Please try again.')
      return { csv, fileName: file.name, ...data }
    },
  })
  const save = useMutation({
    mutationFn: async (csv: string) => {
      const { data, error } = await requests.save(csv)
      if (!data) throw failure(error, 'Nothing was imported. Please try again.')
      return data.imported
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] }),
  })

  const backLink = (
    <Link to=".." relative="path" className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
      {back}
    </Link>
  )
  if (refusal) {
    return (
      <p>
        {refusal} {backLink}
      </p>
    )
  }
  if (save.isSuccess) {
    return (
      <div role="status">
        <h2 className="text-xl font-bold">{count(save.data)} imported</h2>
        {backLink}
      </div>
    )
  }

  const file = preview.data
  const isNew = file?.rows.filter((row) => row.status === 'New').length ?? 0
  return (
    <section aria-labelledby="import">
      {backLink}
      <h2 id="import" className="mt-2 text-xl font-bold">
        {title}
      </h2>
      <p className="mt-2 max-w-prose">{children} You can check everything before it is saved.</p>
      <p className="max-w-prose text-ink-soft">
        In Excel, choose “CSV UTF-8” so that Hindi names are kept. Or{' '}
        <a href={templateUrl(headings)} download={fileName} className="text-cue underline underline-offset-4">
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
            {isNew > 0 ? (
              <Button onClick={() => save.mutate(file.csv)} disabled={save.isPending}>
                Import {count(isNew)}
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
                      <li key={row.line} className="py-2 break-words">
                        <span className="font-semibold">{row.name || 'No name'}</span> <span className="text-ink-soft">line {row.line}</span>
                        {row.details && <p>{row.details}</p>}
                        {row.note && <p className="whitespace-pre-line">{row.note}</p>}
                        {row.reason && <p className="text-ink-soft">{row.reason}</p>}
                      </li>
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
