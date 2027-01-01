import { Link, useOutletContext, useParams } from 'react-router'
import { useCallSheet } from '../api/callSheets'
import { canManageReports } from '../api/reports'
import { canManageSchedule } from '../api/schedule'
import { Button } from '../components/Button'
import { CallSheet } from '../components/CallSheet'
import { LoadError } from '../components/LoadError'
import { OwnReply } from '../components/OwnReply'
import { Replies } from '../components/Replies'
import { ShareCallSheet } from '../components/ShareCallSheet'
import type { CurrentOrganization } from './Organization'

/** The call sheet of one event, for members. */
export function EventCallSheet() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  const { eventId = '' } = useParams()
  const { data, isError, refetch } = useCallSheet(id, eventId)

  return (
    <>
      <Link
        to={`/orgs/${id}/calendar`}
        className="inline-flex min-h-11 items-center text-cue underline underline-offset-4 print:hidden"
      >
        Back to the calendar
      </Link>
      {isError && !data && <LoadError message="The call sheet did not load." onRetry={refetch} />}
      {data === undefined && !isError && <p role="status">Loading the call sheet…</p>}
      {data === null && <p className="mt-4">This event no longer exists.</p>}
      {data && (
        <>
          <div className="my-4 grid gap-4 print:hidden">
            <OwnReply organizationId={id} event={data.event} />
          </div>
          <CallSheet sheet={data.sheet} />
          <Button look="secondary" onClick={() => window.print()} className="mt-4 print:hidden">
            Print
          </Button>
          {canManageReports(role) && (
            <Link to="report" className="ml-5 inline-flex min-h-11 items-center text-cue underline underline-offset-4 print:hidden">
              Attendance and report
            </Link>
          )}
          {canManageSchedule(role) && (
            <>
              <ShareCallSheet organizationId={id} sheet={data.sheet} links={data.links ?? []} />
              {data.event.called.length > 0 && <Replies organizationId={id} event={data.event} />}
            </>
          )}
        </>
      )}
    </>
  )
}
