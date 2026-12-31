import { useState } from 'react'
import { Link } from 'react-router'
import { departmentNames } from '../api/productions'
import { wallNow } from '../api/schedule'
import { describeDue, mine, statusMenuId, taskStatusNames, useOwnTasks, type Task, type TaskStatus } from '../api/tasks'
import { LoadError } from './LoadError'
import { TaskStatusMenu } from './TaskStatusMenu'
import { useFocusAfterMove } from './useFocusAfterMove'

export function OwnTasks({ organizationId, timeZone }: { organizationId: string; timeZone: string }) {
  const { data, isError, refetch } = useOwnTasks(organizationId)
  const [moved, setMoved] = useState('')
  const focusAfterMove = useFocusAfterMove(data)
  const tasks = data?.tasks ?? []
  const today = wallNow(timeZone).slice(0, 10)

  const onMoved = (task: Task, status: TaskStatus) => {
    setMoved(`${task.title} is now ${taskStatusNames[status].toLowerCase()}.`)
    if (status !== 'Done') return
    const place = tasks.findIndex((other) => other.task.id === task.id)
    const neighbour = tasks[place + 1] ?? tasks[place - 1]
    focusAfterMove(neighbour ? statusMenuId(neighbour.task.id) : 'own-tasks')
  }

  if (isError && !data) return <LoadError message="Your tasks did not load." onRetry={refetch} />
  // Stays after the last one is finished, so the page does not jump and the focus has somewhere to go.
  if (tasks.length === 0 && !moved) return null
  return (
    <section aria-labelledby="own-tasks">
      <h2 id="own-tasks" tabIndex={-1} className="text-xl font-bold">
        Your tasks
      </h2>
      <p role="status" className="sr-only">
        {moved}
      </p>
      {tasks.length === 0 && !data?.hasMore && <p className="mt-3">You have no unfinished tasks.</p>}
      {/* Every task shown was finished before the next ones arrived. */}
      {tasks.length === 0 && data?.hasMore && isError && (
        <LoadError message="Your next tasks did not load." onRetry={refetch} />
      )}
      {tasks.length === 0 && data?.hasMore && !isError && <p className="mt-3">Loading your next tasks…</p>}
      {tasks.length > 0 && (
        <ul className="mt-3 divide-y divide-line border-y border-line">
          {tasks.map(({ productionId, productionTitle, task }) => {
            const due = describeDue(task, today)
            return (
              <li key={task.id} className="flex flex-wrap items-start justify-between gap-x-4 gap-y-2 py-3">
                <div className="min-w-0 flex-1 basis-52">
                  <p className="font-semibold break-words">{task.title}</p>
                  <p className={due.isOverdue ? 'font-semibold text-danger' : 'text-ink-soft'}>{due.text}</p>
                  <Link
                    to={`/orgs/${organizationId}/productions/${productionId}/tasks?person=${mine}`}
                    className="inline-flex min-h-11 max-w-full items-center text-cue underline underline-offset-4"
                  >
                    <span className="min-w-0 break-words">
                      {productionTitle}, {departmentNames[task.department]}
                    </span>
                  </Link>
                </div>
                <TaskStatusMenu organizationId={organizationId} productionId={productionId} task={task} onMoved={onMoved} />
              </li>
            )
          })}
        </ul>
      )}
      {tasks.length > 0 && data?.hasMore && <p className="mt-2 text-ink-soft">You have more tasks. Finish one to see the next, or open a production.</p>}
    </section>
  )
}
