import { useEffect } from 'react'
import { Link, useOutletContext, useParams } from 'react-router'
import { canManageReports, useReport } from '../api/reports'
import { eventTypeNames, formatDay, formatTimeOn, formatTimes } from '../api/schedule'
import { AttendanceList } from '../components/AttendanceList'
import { Button } from '../components/Button'
import { LoadError } from '../components/LoadError'
import { PrintedReport } from '../components/PrintedReport'
import { ReportForm } from '../components/ReportForm'
import { ReportNotes } from '../components/ReportNotes'
import type { CurrentOrganization } from './Organization'

/** Who came to an event and what happened there. Used on a phone during it. */
export function EventReport() {
  const { id, role, timeZone } = useOutletContext<CurrentOrganization>()
  const { eventId = '' } = useParams()
  const isAllowed = canManageReports(role)
  const { data, isError, refetch } = useReport(id, eventId, isAllowed, timeZone)

  // Browsers print the title on the page and use it to name a saved PDF.
  const title = data && `Report, ${data.productionTitle}, ${formatDay(data.startsAt)}`
  useEffect(() => {
    if (!title) return
    const before = document.title
    document.title = title
    return () => {
      document.title = before
    }
  }, [title])

  if (!isAllowed) return <p>Only admins, production managers and stage managers can see reports.</p>
  if (isError && !data) return <LoadError message="The report did not load." onRetry={refetch} />
  if (data === undefined) return <p role="status">Loading the report…</p>
  if (data === null) return <p>This event no longer exists.</p>
  return (
    <>
      <div className="grid gap-10 print:hidden">
        <div>
          <Link
            to={`/orgs/${id}/productions/${data.productionId}`}
            className="inline-flex min-h-11 items-center text-cue underline underline-offset-4"
          >
            Back to {data.productionTitle}
          </Link>
          <h2 className="mt-2 text-2xl font-bold break-words">
            Report: {eventTypeNames[data.type].toLowerCase()}
            {data.title && `, ${data.title}`}
          </h2>
          <p className="mt-1">
            {formatDay(data.startsAt)}, {formatTimes(data)}
            {data.venueName && `, ${data.venueName}`}
          </p>
          <p className="mt-2 max-w-prose text-ink-soft">Only admins, production managers and stage managers can see this page.</p>
          {data.isCancelled ? (
            <p className="mt-3 font-bold text-danger">This event was cancelled, so nothing can be added.</p>
          ) : (
            !data.isOpen && (
              <p className="mt-3 font-semibold">
                You can take attendance and write the report from {formatTimeOn(data.opensAt, data.startsAt)} on{' '}
                {formatDay(data.startsAt)}.
              </p>
            )
          )}
        </div>
        <AttendanceList report={data} />
        <ReportForm key={data.eventId} organizationId={id} report={data} />
        <ReportNotes organizationId={id} report={data} />
        <div>
          <Button look="secondary" onClick={() => window.print()}>
            Print
          </Button>
        </div>
      </div>
      <PrintedReport report={data} />
    </>
  )
}
