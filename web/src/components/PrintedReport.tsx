import { departmentNames } from '../api/productions'
import { attendanceNames, countAttendance, type EventReport } from '../api/reports'
import { eventTypeNames, formatDay, formatTimeOn, formatTimes } from '../api/schedule'

/** The report on paper, as it was last saved. Forms do not print well. */
export function PrintedReport({ report }: { report: EventReport }) {
  const { startedAt, endedAt, workDone, notes, incidents } = report.report
  const texts = [
    { title: 'Work done', text: workDone },
    { title: 'General notes', text: notes },
    { title: 'Injuries and incidents', text: incidents },
  ].filter(({ text }) => text)
  return (
    <article className="hidden text-sm break-words print:block">
      <h2 className="text-2xl font-bold">{report.productionTitle}</h2>
      <p className="text-lg">
        Report: {eventTypeNames[report.type].toLowerCase()}
        {report.title && `, ${report.title}`}
      </p>
      {report.isCancelled && <p className="text-lg font-bold uppercase">Cancelled</p>}
      <p className="mt-3">
        {formatDay(report.startsAt)}, {formatTimes(report)}
        {report.venueName && `, ${report.venueName}`}
      </p>
      {(startedAt || endedAt) && (
        <p>
          {[
            startedAt && `Actual start ${formatTimeOn(startedAt, report.startsAt)}`,
            endedAt && `actual end ${formatTimeOn(endedAt, report.startsAt)}`,
          ]
            .filter(Boolean)
            .join(', ')}
        </p>
      )}
      {texts.map(({ title, text }) => (
        <section key={title} className="mt-4">
          <h3 className="text-base font-bold">{title}</h3>
          <p className="whitespace-pre-line">{text}</p>
        </section>
      ))}
      {report.notes.length > 0 && (
        <section className="mt-4">
          <h3 className="text-base font-bold">Notes for departments</h3>
          <ul>
            {report.notes.map((note) => (
              <li key={note.id} className="whitespace-pre-line">
                <span className="font-semibold">{departmentNames[note.department]}:</span> {note.text}
              </li>
            ))}
          </ul>
        </section>
      )}
      {report.people.length > 0 && (
        <table className="mt-4 w-full table-fixed text-left">
          <caption className="text-left text-base font-bold">Attendance: {countAttendance(report.people)}</caption>
          <thead>
            <tr className="border-b-2 border-ink">
              <th scope="col" className="w-28 py-1 pr-3">
                Called
              </th>
              <th scope="col" className="py-1 pr-3">
                Name
              </th>
              <th scope="col" className="py-1">
                Attendance
              </th>
            </tr>
          </thead>
          <tbody className="divide-y divide-line">
            {report.people.map((person) => (
              <tr key={person.contactId}>
                <td className="py-0.5 pr-3">{formatTimeOn(person.startsAt, report.startsAt)}</td>
                <td className="py-0.5 pr-3">{person.name}</td>
                <td className="py-0.5">
                  {person.attendance ? attendanceNames[person.attendance] : 'Not recorded'}
                  {person.minutesLate && `, ${person.minutesLate} min`}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </article>
  )
}
