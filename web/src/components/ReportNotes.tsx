import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router'
import { api } from '../api/client'
import { setDraft, useDraft } from '../api/drafts'
import { failure } from '../api/organizations'
import { departmentNames, useProduction, type Department } from '../api/productions'
import { reportKey, type EventReport, type ReportNote } from '../api/reports'
import { taskStatusNames } from '../api/tasks'
import { Button } from './Button'
import { ConfirmDialog } from './ConfirmDialog'
import { Dialog } from './Dialog'
import { TaskForm } from './TaskForm'
import { DepartmentField } from './TeamForm'

interface Props {
  organizationId: string
  report: EventReport
}

/** What each department should know, and the tasks made from that. */
export function ReportNotes({ organizationId, report }: Props) {
  const [open, setOpen] = useState<{ kind: 'edit' | 'delete' | 'task'; note: ReportNote }>()
  const team = useProduction(organizationId, report.productionId).data?.team
  const queryClient = useQueryClient()
  // An answer that arrives late must not close a dialog that was opened after it was closed.
  const close = () => setOpen((now) => (now === open ? undefined : now))
  const remove = useMutation({
    mutationFn: async ({ note: { id: noteId } }: NonNullable<typeof open>) => {
      const { response } = await api.DELETE('/api/orgs/{organizationId}/events/{eventId}/report/notes/{noteId}', {
        params: { path: { organizationId, eventId: report.eventId, noteId } },
      })
      if (!response.ok && response.status !== 404) throw new Error('The note was not deleted. Please try again.')
      await queryClient.invalidateQueries({ queryKey: reportKey(organizationId, report.eventId) })
    },
    onSuccess: (_, deleted) => setOpen((now) => (now === deleted ? undefined : now)),
  })

  return (
    <section aria-labelledby="notes">
      <h3 id="notes" className="text-xl font-bold">
        Notes for departments
      </h3>
      {report.notes.length === 0 && <p className="mt-2">No notes yet.</p>}
      {report.notes.length > 0 && (
        <ul className="mt-3 max-w-prose divide-y divide-line border-y border-line">
          {report.notes.map((note) => (
            <li key={note.id} className="py-3">
              <p className="break-words whitespace-pre-line">
                <span className="font-semibold">{departmentNames[note.department]}:</span> {note.text}
              </p>
              {note.task && (
                <p className="break-words text-ink-soft">
                  Task:{' '}
                  <Link
                    to={`/orgs/${organizationId}/productions/${report.productionId}/tasks`}
                    className="text-cue underline underline-offset-4"
                  >
                    {note.task.title}
                  </Link>{' '}
                  ({taskStatusNames[note.task.status].toLowerCase()})
                </p>
              )}
              <div className="flex flex-wrap gap-x-5">
                {!note.task && team && <Action label="Make a task" note={note} onClick={() => setOpen({ kind: 'task', note })} />}
                {report.isOpen && <Action label="Edit" note={note} onClick={() => setOpen({ kind: 'edit', note })} />}
                <Action
                  label="Delete"
                  note={note}
                  onClick={() => {
                    remove.reset()
                    setOpen({ kind: 'delete', note })
                  }}
                />
              </div>
            </li>
          ))}
        </ul>
      )}
      {report.isOpen && (
        <div className="mt-4 max-w-prose">
          <NoteForm organizationId={organizationId} eventId={report.eventId} />
        </div>
      )}
      {open?.kind === 'edit' && (
        <Dialog title="Edit note" onClose={close}>
          <div className="mt-4">
            <NoteForm organizationId={organizationId} eventId={report.eventId} note={open.note} onClose={close} />
          </div>
        </Dialog>
      )}
      {open?.kind === 'delete' && (
        <ConfirmDialog
          title="Delete this note?"
          action="Delete"
          isDanger
          isPending={remove.isPending}
          error={remove.error?.message}
          onConfirm={() => remove.mutate(open)}
          onClose={close}
        >
          <p className="whitespace-pre-line">{open.note.text}</p>
          {open.note.task && <p className="mt-2">The task made from it stays.</p>}
        </ConfirmDialog>
      )}
      {open?.kind === 'task' && team && (
        <TaskForm
          organizationId={organizationId}
          productionId={report.productionId}
          team={team}
          fromNote={{ ...open.note, eventId: report.eventId }}
          onClose={close}
        />
      )}
    </section>
  )
}

function Action({ label, note, onClick }: { label: string; note: ReportNote; onClick: () => void }) {
  return (
    <button
      type="button"
      aria-label={`${label}: ${note.text}`}
      onClick={onClick}
      className="min-h-11 font-semibold text-cue underline underline-offset-4"
    >
      {label}
    </button>
  )
}

interface NoteFormProps {
  organizationId: string
  eventId: string
  /** Left out when adding one. */
  note?: ReportNote
  onClose?: () => void
}

function NoteForm({ organizationId, eventId, note, onClose }: NoteFormProps) {
  const [department, setDepartment] = useState<Department>(note?.department ?? 'StageManagement')
  const [edited, setEdited] = useState(note?.text ?? '')
  // A new note is kept while the page shows something else. A dialog is only closed on purpose.
  const draftKey = `note ${eventId}`
  const draft = useDraft<string>(draftKey)
  const text = note ? edited : (draft ?? '')
  const setText = note ? setEdited : (next: string) => setDraft<string>(draftKey, () => next || undefined)
  const queryClient = useQueryClient()
  const save = useMutation({
    mutationFn: async () => {
      const body = { department, text }
      const path = { organizationId, eventId }
      const { response, error } = note
        ? await api.PUT('/api/orgs/{organizationId}/events/{eventId}/report/notes/{noteId}', {
            params: { path: { ...path, noteId: note.id } },
            // Only what differs is changed, and refused if it is no longer what the form showed.
            body: { from: { department: note.department, text: note.text }, to: body },
          })
        : await api.POST('/api/orgs/{organizationId}/events/{eventId}/report/notes', { params: { path }, body })
      if (!response.ok) throw failure(error, 'The note was not saved. Please try again.')
      await queryClient.invalidateQueries({ queryKey: reportKey(organizationId, eventId) })
    },
    onSuccess: () => {
      setText('')
      onClose?.()
    },
  })

  return (
    <form
      className="grid gap-4"
      onSubmit={(event) => {
        event.preventDefault()
        save.mutate()
      }}
    >
      <DepartmentField value={department} onChange={setDepartment} />
      <label className="font-semibold">
        {note ? 'Note' : 'New note'}
        <textarea
          value={text}
          onChange={(event) => setText(event.target.value)}
          required
          // Typing on while it saves would be lost.
          readOnly={save.isPending}
          maxLength={1000}
          rows={3}
          className="field mt-1 w-full py-2 font-normal"
        />
      </label>
      {save.isError && (
        <p role="alert" className="font-semibold text-danger">
          {save.error.message}
        </p>
      )}
      <div className="flex flex-wrap gap-3">
        <Button type="submit" look={note ? 'primary' : 'secondary'} disabled={save.isPending}>
          {note ? 'Save' : 'Add note'}
        </Button>
        {onClose && (
          <Button look="secondary" onClick={onClose}>
            Cancel
          </Button>
        )}
      </div>
    </form>
  )
}
