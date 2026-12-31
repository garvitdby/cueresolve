import { expect, test } from 'vitest'
import { describeDue, filterTasks, mine, moveOwnTask, nobody, type Task } from './tasks'

const task = (title: string, details: Partial<Task> = {}): Task => ({
  id: title,
  title,
  department: 'Props',
  status: 'ToDo',
  dueOn: null,
  note: null,
  assigneeName: null,
  isYours: false,
  contactId: null,
  ...details,
})

test.each([
  [{ dueOn: null }, 'No due date', false],
  [{ dueOn: '2027-01-11' }, 'Overdue, was due 11 Jan 2027', true],
  [{ dueOn: '2027-01-11', status: 'Done' as const }, 'Due 11 Jan 2027', false],
  [{ dueOn: '2027-01-12' }, 'Due today', false],
  [{ dueOn: '2027-01-12', status: 'Done' as const }, 'Due 12 Jan 2027', false],
  [{ dueOn: '2027-01-13' }, 'Due 13 Jan 2027', false],
])('%o on 12 January reads as "%s"', (details, text, isOverdue) => {
  expect(describeDue(task('Sword', details), '2027-01-12')).toEqual({ text, isOverdue })
})

test('tasks are filtered by department and person', () => {
  const tasks = [
    task('Sword', { assigneeName: 'Ravi', isYours: true }),
    task('Skull', { assigneeName: 'Asha' }),
    task('Fog', { department: 'Lights' }),
  ]
  const titles = (department: string, person: string) => filterTasks(tasks, { department, person }).map(({ title }) => title)
  expect(titles('', '')).toEqual(['Sword', 'Skull', 'Fog'])
  expect(titles('Props', '')).toEqual(['Sword', 'Skull'])
  expect(titles('', 'Asha')).toEqual(['Skull'])
  expect(titles('', mine)).toEqual(['Sword'])
  expect(titles('', nobody)).toEqual(['Fog'])
  expect(titles('Props', nobody)).toEqual([])
})

test('an own task keeps its place when started and leaves the list when finished', () => {
  const own = {
    hasMore: true,
    tasks: ['Sword', 'Skull'].map((title) => ({ productionId: 'p', productionTitle: 'Hamlet', task: task(title) })),
  }
  const list = (status: 'InProgress' | 'Done') => moveOwnTask(own, 'Sword', status).tasks.map(({ task }) => [task.title, task.status])
  expect(list('InProgress')).toEqual([['Sword', 'InProgress'], ['Skull', 'ToDo']])
  expect(list('Done')).toEqual([['Skull', 'ToDo']])
  expect(moveOwnTask(own, 'Sword', 'Done').hasMore).toBe(true)
})
