import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import type { Role } from './organizations'
import { formatDate, productionsKey } from './productions'
import type { components } from './schema'

export type Task = components['schemas']['TaskResponse']
export type OwnTasks = components['schemas']['OwnTasksResponse']
export type TaskStatus = components['schemas']['TaskItemStatus']

export const taskStatusNames: Record<TaskStatus, string> = {
  ToDo: 'To do',
  InProgress: 'In progress',
  Done: 'Done',
}
export const taskStatuses = Object.keys(taskStatusNames) as TaskStatus[]

/** Finds the menu again after its task has moved. */
export const statusMenuId = (taskId: string) => `task-status-${taskId}`

/** The server enforces this; the app only uses it to hide what would be refused. */
export const canManageTasks = (role: Role) => role === 'Admin' || role === 'ProductionManager' || role === 'StageManager'

export const tasksKey = (organizationId: string, productionId: string) => [...productionsKey(organizationId), productionId, 'tasks']

/** In the order to do them, with finished ones last. */
export function useTasks(organizationId: string, productionId: string) {
  return useQuery({
    queryKey: tasksKey(organizationId, productionId),
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/productions/{productionId}/tasks', {
        params: { path: { organizationId, productionId } },
      })
      if (!data) throw new Error('Could not load the tasks')
      return data
    },
  })
}

export const ownTasksKey = (organizationId: string) => ['organizations', organizationId, 'my-tasks']

/** The next unfinished ones, in the order to do them. */
export function useOwnTasks(organizationId: string) {
  return useQuery({
    queryKey: ownTasksKey(organizationId),
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/my-tasks', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load your tasks')
      return data
    },
  })
}

/** Finished ones leave the list. */
export function moveOwnTask(own: OwnTasks, taskId: string, status: TaskStatus): OwnTasks {
  return {
    ...own,
    tasks: own.tasks
      .map((other) => (other.task.id === taskId ? { ...other, task: { ...other.task, status } } : other))
      .filter(({ task }) => task.status !== 'Done'),
  }
}

/** Both days are calendar days in the organization, written as 2027-01-12. */
export function describeDue({ dueOn, status }: Pick<Task, 'dueOn' | 'status'>, today: string) {
  if (!dueOn) return { text: 'No due date', isOverdue: false }
  if (status !== 'Done' && dueOn < today) return { text: `Overdue, was due ${formatDate(dueOn)}`, isOverdue: true }
  return { text: dueOn === today && status !== 'Done' ? 'Due today' : `Due ${formatDate(dueOn)}`, isOverdue: false }
}

export const mine = '@me'
export const nobody = '@nobody'

/** By name, because members who do not manage tasks get no other way to tell people apart. */
export function filterTasks(tasks: Task[], { department, person }: { department: string; person: string }) {
  return tasks.filter(
    (task) =>
      (!department || task.department === department) &&
      (!person || (person === mine ? task.isYours : person === nobody ? !task.assigneeName : task.assigneeName === person)),
  )
}
