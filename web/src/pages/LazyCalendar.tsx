import { lazy, Suspense } from 'react'

// Loaded when opened, because the calendar library is large.
const Calendar = lazy(() => import('./Calendar').then((page) => ({ default: page.Calendar })))

export function LazyCalendar() {
  return (
    <Suspense fallback={<p role="status">Loading calendar…</p>}>
      <Calendar />
    </Suspense>
  )
}
