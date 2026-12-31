import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import {
  moveOwnTask,
  ownTasksKey,
  statusMenuId,
  tasksKey,
  taskStatuses,
  taskStatusNames,
  type OwnTasks,
  type Task,
  type TaskStatus,
} from '../api/tasks'

interface Props {
  organizationId: string
  productionId: string
  task: Task
  /** Just before the task moves to its new place on the page. */
  onMoved: (task: Task, status: TaskStatus) => void
}

export function TaskStatusMenu({ organizationId, productionId, task, onMoved }: Props) {
  const queryClient = useQueryClient()
  const lastKey = useRef('')
  const [choice, setChoice] = useState<TaskStatus>()
  const move = useMutation({
    mutationFn: async (status: TaskStatus) => {
      const { response, error } = await api.PUT('/api/orgs/{organizationId}/productions/{productionId}/tasks/{taskId}/status', {
        params: { path: { organizationId, productionId, taskId: task.id } },
        body: { status },
      })
      if (response.status === 404) throw new Error('This task no longer exists.')
      if (response.status === 403) throw new Error('This task is no longer yours to change.')
      if (!response.ok) throw failure(error, 'The status was not saved. Please try again.')
    },
    onSuccess: async (_, status) => {
      // Shown from here on, even if loading the list again fails.
      const queryKey = tasksKey(organizationId, productionId)
      const ownKey = ownTasksKey(organizationId)
      await Promise.all([queryClient.cancelQueries({ queryKey }), queryClient.cancelQueries({ queryKey: ownKey })])
      onMoved(task, status)
      queryClient.setQueryData<Task[]>(queryKey, (tasks) =>
        tasks?.map((other) => (other.id === task.id ? { ...other, status } : other)),
      )
      queryClient.setQueryData<OwnTasks>(ownKey, (own) => own && moveOwnTask(own, task.id, status))
      void queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
    },
  })
  const save = (status: TaskStatus) => {
    setChoice(undefined)
    if (status !== task.status) move.mutate(status)
  }

  return (
    <div>
      <select
        id={statusMenuId(task.id)}
        aria-label={`Status of ${task.title}`}
        value={choice ?? (move.isPending ? move.variables : task.status)}
        onPointerDown={() => (lastKey.current = '')}
        onKeyDown={(event) => {
          lastKey.current = event.key
          if (event.key === 'Escape') setChoice(undefined)
          if (event.key === 'Enter' && choice) {
            event.preventDefault()
            save(choice)
          }
        }}
        onBlur={() => choice && save(choice)}
        // Not disabled while saving, because that would drop the keyboard focus.
        onChange={(event) => {
          if (move.isPending) return
          const status = event.target.value as TaskStatus
          // On Windows every arrow key press in a closed menu is a change, also on the way to another option.
          if (['', 'Enter', ' ', 'Tab'].includes(lastKey.current)) save(status)
          else setChoice(status)
        }}
        className="field"
      >
        {taskStatuses.map((status) => (
          <option key={status} value={status}>
            {taskStatusNames[status]}
          </option>
        ))}
      </select>
      {choice && choice !== task.status && (
        <p role="status" className="mt-1 text-ink-soft">
          Press Enter to save
        </p>
      )}
      {move.isError && (
        <p role="alert" className="mt-1 font-semibold text-danger">
          {move.error.message}
        </p>
      )}
    </div>
  )
}
