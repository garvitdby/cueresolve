import { useEffect, useRef, useState } from 'react'
import { Link, useOutletContext, useParams, useSearchParams } from 'react-router'
import { departmentNames, departments, useProduction, type Department } from '../api/productions'
import { wallNow } from '../api/schedule'
import {
  canManageTasks,
  describeDue,
  filterTasks,
  mine,
  nobody,
  statusMenuId,
  taskStatuses,
  taskStatusNames,
  useTasks,
  type Task,
  type TaskStatus,
} from '../api/tasks'
import { Button } from '../components/Button'
import { Filter } from '../components/Filter'
import { LoadError } from '../components/LoadError'
import { TaskForm } from '../components/TaskForm'
import { TaskStatusMenu } from '../components/TaskStatusMenu'
import type { CurrentOrganization } from './Organization'

const maxFinishedOnBoard = 20

export function Tasks() {
  const { id, role, timeZone } = useOutletContext<CurrentOrganization>()
  const { productionId = '' } = useParams()
  const production = useProduction(id, productionId)
  const { data, isError, refetch } = useTasks(id, productionId)
  const [params, setParams] = useSearchParams()
  const [open, setOpen] = useState<'add' | Task>()
  const [moved, setMoved] = useState('')
  const focusNext = useRef<string>(undefined)
  const canManage = canManageTasks(role)
  const today = wallNow(timeZone).slice(0, 10)

  const names = [...new Set((data ?? []).flatMap(({ assigneeName }) => assigneeName ?? []))].sort((a, b) => a.localeCompare(b))
  const people: [string, string][] = [[mine, 'Me'], [nobody, 'Nobody yet'], ...names.map((name): [string, string] => [name, name])]
  // A link can name someone who has no task any more. That must not hide every task behind a filter that reads "All".
  const known = (name: string, options: string[]) => {
    const value = params.get(name) ?? ''
    return options.includes(value) ? value : ''
  }
  const department = known('department', departments)
  const person = known('person', people.map(([value]) => value))
  const isBoard = params.get('view') === 'board'
  const setParam = (name: string, value: string) =>
    setParams(
      (previous) => {
        const next = new URLSearchParams(previous)
        if (value) next.set(name, value)
        else next.delete(name)
        return next
      },
      { replace: true },
    )

  const shown = filterTasks(data ?? [], { department, person })
  const unfinished = shown.filter(({ status }) => status !== 'Done')
  const finished = shown.filter(({ status }) => status === 'Done')

  const onMoved = (task: Task, status: TaskStatus) => {
    setMoved(`${task.title} is now ${taskStatusNames[status].toLowerCase()}.`)
    const group = isBoard || task.status === 'Done' ? shown.filter((other) => other.status === task.status) : unfinished
    const place = group.findIndex((other) => other.id === task.id)
    const withMenu = (other: Task) => other.id !== task.id && (canManage || other.isYours)
    const neighbour = group.slice(place + 1).find(withMenu) ?? group.slice(0, Math.max(place, 0)).findLast(withMenu)
    focusNext.current = neighbour ? statusMenuId(neighbour.id) : 'tasks'
  }
  // A menu that moved elsewhere loses the focus. Going on beside its old place keeps the page still.
  useEffect(() => {
    const id = focusNext.current
    focusNext.current = undefined
    if (id && document.activeElement === document.body) document.getElementById(id)?.focus({ preventScroll: true })
  }, [data])
  const item = (task: Task) => (
    <TaskItem
      key={task.id}
      organizationId={id}
      productionId={productionId}
      task={task}
      today={today}
      canManage={canManage}
      onEdit={() => setOpen(task)}
      onMoved={onMoved}
    />
  )

  if (production.data === null) {
    return (
      <>
        <h2 className="text-xl font-bold">This production does not exist</h2>
        <p className="mt-3">
          It may have been deleted.{' '}
          <Link to={`/orgs/${id}/productions`} className="text-cue underline underline-offset-4">
            See all productions
          </Link>
          .
        </p>
      </>
    )
  }

  return (
    <section aria-labelledby="tasks">
      <Link
        to={`/orgs/${id}/productions/${productionId}`}
        className="inline-flex min-h-11 items-center text-cue underline underline-offset-4"
      >
        Back to {production.data?.production.title ?? 'the production'}
      </Link>
      <div className="mt-2 flex flex-wrap items-center justify-between gap-3">
        <h2 id="tasks" tabIndex={-1} className="text-xl font-bold">
          Tasks
        </h2>
        <div className="flex flex-wrap gap-3">
          <div role="group" aria-label="View" className="flex">
            {[
              { label: 'List', value: '' },
              { label: 'Board', value: 'board' },
            ].map(({ label, value }) => (
              <button
                key={label}
                type="button"
                aria-pressed={isBoard === (value === 'board')}
                onClick={() => setParam('view', value)}
                className="min-h-11 border border-ink-soft bg-sheet px-4 font-semibold first:rounded-l last:-ml-px last:rounded-r aria-pressed:bg-ink aria-pressed:text-white"
              >
                {label}
              </button>
            ))}
          </div>
          {canManage && (
            <Button onClick={() => setOpen('add')} disabled={!production.data}>
              Add task
            </Button>
          )}
        </div>
      </div>
      <div className="mt-4 grid grid-cols-2 gap-3 sm:max-w-xl">
        <Filter
          label="Department"
          value={department}
          onChange={(value) => setParam('department', value)}
          options={departments.map((option) => [option, departmentNames[option]])}
        />
        <Filter label="Person" value={person} onChange={(value) => setParam('person', value)} options={people} />
      </div>
      <p role="status" className="sr-only">
        {moved}
      </p>

      {canManage && production.isError && !production.data && (
        <LoadError message="The team did not load, so tasks cannot be added or edited." onRetry={production.refetch} />
      )}
      {isError && !data && <LoadError message="The tasks did not load." onRetry={refetch} />}
      {!data && !isError && (
        <p role="status" className="mt-4">
          Loading tasks…
        </p>
      )}
      {data?.length === 0 && (
        <p className="mt-4">{canManage ? 'No tasks yet. Add what each department has to get done.' : 'No tasks yet.'}</p>
      )}
      {!!data?.length && shown.length === 0 && <p className="mt-4">No task matches these filters.</p>}

      {isBoard && shown.length > 0 && (
        <div className="mt-5 grid items-start gap-6 md:grid-cols-3">
          {taskStatuses.map((status) => {
            const column = shown.filter((task) => task.status === status)
            const isCut = status === 'Done' && column.length > maxFinishedOnBoard
            return (
              <section key={status} aria-labelledby={`column-${status}`} className="min-w-0">
                <h3 id={`column-${status}`} className="font-bold">
                  {taskStatusNames[status]} <span className="font-normal text-ink-soft">({column.length})</span>
                </h3>
                <ul className="mt-2 grid gap-3 *:rounded *:border *:border-line *:bg-sheet *:px-3">
                  {(isCut ? column.slice(0, maxFinishedOnBoard) : column).map(item)}
                </ul>
                {column.length === 0 && <p className="text-ink-soft">Nothing here.</p>}
                {isCut && <p className="mt-2 text-ink-soft">The latest {maxFinishedOnBoard}. The list has them all.</p>}
              </section>
            )
          })}
        </div>
      )}
      {!isBoard && shown.length > 0 && (
        <>
          {unfinished.length > 0 ? (
            <ul className="mt-4 divide-y divide-line border-y border-line">{unfinished.map(item)}</ul>
          ) : (
            <p className="mt-4">Everything here is done.</p>
          )}
          {finished.length > 0 && (
            <details className="mt-4">
              <summary className="flex min-h-11 cursor-pointer items-center text-cue underline underline-offset-4">
                Finished ({finished.length})
              </summary>
              <ul className="mt-2 divide-y divide-line border-y border-line">{finished.map(item)}</ul>
            </details>
          )}
        </>
      )}

      {open && production.data && (
        <TaskForm
          organizationId={id}
          productionId={productionId}
          team={production.data.team}
          task={open === 'add' ? undefined : open}
          department={(department || undefined) as Department | undefined}
          onClose={() => setOpen(undefined)}
        />
      )}
    </section>
  )
}

interface TaskItemProps {
  organizationId: string
  productionId: string
  task: Task
  today: string
  canManage: boolean
  onEdit: () => void
  onMoved: (task: Task, status: TaskStatus) => void
}

function TaskItem({ organizationId, productionId, task, today, canManage, onEdit, onMoved }: TaskItemProps) {
  const due = describeDue(task, today)
  return (
    <li className="flex flex-wrap items-start justify-between gap-x-4 gap-y-2 py-3">
      <div className="min-w-0 flex-1 basis-52">
        <p className="font-semibold break-words">{task.title}</p>
        <p className="break-words text-ink-soft">
          {departmentNames[task.department]}, {task.assigneeName ?? 'nobody yet'}
          {task.isYours && ' (you)'}
        </p>
        <p className={due.isOverdue ? 'font-semibold text-danger' : 'text-ink-soft'}>{due.text}</p>
        {task.note && (
          <details>
            <summary className="flex min-h-11 cursor-pointer items-center text-cue underline underline-offset-4">Note</summary>
            <p className="pb-2 break-words whitespace-pre-line">{task.note}</p>
          </details>
        )}
      </div>
      <div className="flex items-start gap-3">
        {canManage || task.isYours ? (
          <TaskStatusMenu organizationId={organizationId} productionId={productionId} task={task} onMoved={onMoved} />
        ) : (
          <p className="font-semibold">{taskStatusNames[task.status]}</p>
        )}
        {canManage && (
          <button
            type="button"
            aria-label={`Edit ${task.title}`}
            onClick={onEdit}
            className="min-h-11 min-w-11 font-semibold text-cue underline underline-offset-4"
          >
            Edit
          </button>
        )}
      </div>
    </li>
  )
}
