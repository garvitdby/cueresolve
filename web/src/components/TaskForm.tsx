import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import type { Department, TeamEntry } from '../api/productions'
import { taskFromNote } from '../api/reports'
import type { Task } from '../api/tasks'
import { Button } from './Button'
import { ConfirmDialog } from './ConfirmDialog'
import { Dialog } from './Dialog'
import { DepartmentField } from './TeamForm'

interface Props {
  organizationId: string
  productionId: string
  team: TeamEntry[]
  /** As it was when the form was opened. Left out when adding one. */
  task?: Task
  department?: Department
  /** The note of a report that the new task is made from. */
  fromNote?: { id: string; eventId: string; department: Department; text: string }
  onClose: () => void
}

export function TaskForm({ organizationId, productionId, team, task, department: suggested, fromNote, onClose }: Props) {
  const suggestion = fromNote && taskFromNote(fromNote.text)
  const [title, setTitle] = useState(task?.title ?? suggestion?.title ?? '')
  const [department, setDepartment] = useState<Department>(task?.department ?? fromNote?.department ?? suggested ?? 'Production')
  const [contactId, setContactId] = useState(task?.contactId ?? '')
  const [dueOn, setDueOn] = useState(task?.dueOn ?? '')
  const [note, setNote] = useState(task?.note ?? suggestion?.note ?? '')
  const [isDeleting, setIsDeleting] = useState(false)
  const queryClient = useQueryClient()
  const onSuccess = async () => {
    await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
    onClose()
  }

  // Someone in two departments is one person here. A finished task can still name someone who has left the team.
  const people = new Map(team.flatMap(({ contactId, name }) => (contactId ? [[contactId, name]] : [])))
  if (task?.contactId && task.assigneeName && !people.has(task.contactId)) people.set(task.contactId, task.assigneeName)

  const save = useMutation({
    mutationFn: async () => {
      const body = { title, department, contactId: contactId || null, dueOn: dueOn || null, note: note || null }
      const { response, error } = task
        ? await api.PUT('/api/orgs/{organizationId}/productions/{productionId}/tasks/{taskId}', {
            params: { path: { organizationId, productionId, taskId: task.id } },
            // Only what differs is changed, so this cannot undo what someone else changed meanwhile.
            body: { from: task, to: body },
          })
        : fromNote
          ? await api.POST('/api/orgs/{organizationId}/events/{eventId}/report/notes/{noteId}/task', {
              params: { path: { organizationId, eventId: fromNote.eventId, noteId: fromNote.id } },
              body,
            })
          : await api.POST('/api/orgs/{organizationId}/productions/{productionId}/tasks', {
              params: { path: { organizationId, productionId } },
              body,
            })
      if (!response.ok) throw failure(error, 'The task was not saved. Please try again.')
    },
    onSuccess,
  })
  const remove = useMutation({
    mutationFn: async (taskId: string) => {
      const { response } = await api.DELETE('/api/orgs/{organizationId}/productions/{productionId}/tasks/{taskId}', {
        params: { path: { organizationId, productionId, taskId } },
      })
      if (!response.ok && response.status !== 404) throw new Error('The task was not deleted. Please try again.')
    },
    onSuccess,
  })

  if (task && isDeleting) {
    return (
      <ConfirmDialog
        title="Delete this task?"
        action="Delete"
        isDanger
        isPending={remove.isPending}
        error={remove.error?.message}
        onConfirm={() => remove.mutate(task.id)}
        onClose={onClose}
      >
        <p className="font-semibold">{task.title}</p>
        <p className="mt-2">This cannot be undone. If the work is finished, set the task to Done instead.</p>
      </ConfirmDialog>
    )
  }

  return (
    <Dialog title={task ? 'Edit task' : 'Add task'} onClose={onClose}>
      {fromNote && (
        <p className="mt-3 font-semibold">Every member can read tasks, unlike the report. Leave out anything private.</p>
      )}
      <form
        className="mt-4 grid gap-4"
        onSubmit={(event) => {
          event.preventDefault()
          save.mutate()
        }}
      >
        <label className="font-semibold">
          Task
          <input
            value={title}
            onChange={(event) => setTitle(event.target.value)}
            required
            maxLength={200}
            autoComplete="off"
            placeholder="Find a sword for act 5"
            className="field mt-1 w-full font-normal"
          />
        </label>
        <DepartmentField value={department} onChange={setDepartment} />
        <div>
          <label className="font-semibold">
            Who does it (optional)
            <select
              value={contactId}
              onChange={(event) => setContactId(event.target.value)}
              className="field mt-1 w-full font-normal"
            >
              <option value="">Nobody yet</option>
              {[...people].map(([id, name]) => (
                <option key={id} value={id}>
                  {name}
                </option>
              ))}
            </select>
          </label>
          {people.size === 0 && <p className="text-ink-soft">Add people to the production’s team to choose them here.</p>}
        </div>
        <label className="font-semibold">
          Due date (optional)
          <input
            type="date"
            value={dueOn}
            onChange={(event) => setDueOn(event.target.value)}
            className="field mt-1 w-full font-normal"
          />
        </label>
        <div>
          <label className="font-semibold">
            Note (optional)
            <textarea
              value={note}
              onChange={(event) => setNote(event.target.value)}
              maxLength={2000}
              rows={3}
              className="field mt-1 w-full py-2 font-normal"
            />
          </label>
          <p className="text-ink-soft">Everyone in your organization can read this.</p>
        </div>
        {save.isError && (
          <p role="alert" className="font-semibold break-words text-danger">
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
      {task && (
        <div className="mt-5 border-t border-line pt-3">
          <button
            type="button"
            onClick={() => setIsDeleting(true)}
            className="min-h-11 font-semibold text-danger underline underline-offset-4"
          >
            Delete task
          </button>
        </div>
      )}
    </Dialog>
  )
}
