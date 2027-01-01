import { useEffect } from 'react'
import { jobOf, sheetName, type CallSheet as Sheet } from '../api/callSheets'
import { sceneName } from '../api/casting'
import { eventTypeNames, formatDay, formatTimeOn, formatTimes } from '../api/schedule'

/** Who comes when and where. Anyone with a link can see it, so nothing private belongs here. */
export function CallSheet({ sheet }: { sheet: Sheet }) {
  // Browsers print the title on the page and use it to name a saved PDF.
  const title = `Call sheet, ${sheetName(sheet)}, ${formatDay(sheet.startsAt)}`
  useEffect(() => {
    const before = document.title
    document.title = title
    return () => {
      document.title = before
    }
  }, [title])

  const hasTimes = sheet.scenes.some(({ startsAt }) => startsAt)
  return (
    <article className="border border-line bg-sheet p-5 break-words sm:p-8 print:border-0 print:p-0 print:text-sm">
      <p className="text-ink-soft">{sheet.organizationName}</p>
      <h2 className="text-2xl font-bold sm:text-3xl">{sheet.productionTitle}</h2>
      <p className="text-lg">
        Call sheet: {eventTypeNames[sheet.type].toLowerCase()}
        {sheet.title && `, ${sheet.title}`}
      </p>
      {sheet.isCancelled && (
        <p className="mt-4 border-4 border-danger p-3 text-center text-3xl font-bold text-danger uppercase">Cancelled</p>
      )}
      <dl className="mt-5 grid gap-4 sm:grid-cols-2 print:grid-cols-2 [&_dt]:text-ink-soft">
        <div>
          <dt>When</dt>
          <dd className="text-lg font-semibold">{formatDay(sheet.startsAt)}</dd>
          <dd className="text-lg font-semibold">{formatTimes(sheet)}</dd>
        </div>
        <div>
          <dt>Where</dt>
          <dd className="text-lg font-semibold">{sheet.venueName ?? 'Not decided yet'}</dd>
          {sheet.venueAddress && <dd className="whitespace-pre-line">{sheet.venueAddress}</dd>}
        </div>
        {sheet.note && (
          <div className="sm:col-span-2 print:col-span-2">
            <dt>Note</dt>
            <dd className="whitespace-pre-line">{sheet.note}</dd>
          </div>
        )}
      </dl>
      {sheet.scenes.length > 0 && (
        <table className="mt-6 w-full text-left">
          <caption className="text-left text-lg font-bold">Scenes</caption>
          <thead>
            <tr className="border-b-2 border-ink">
              {hasTimes && (
                <th scope="col" className="w-28 py-1 pr-3 align-bottom">
                  Time
                </th>
              )}
              <th scope="col" className="py-1 align-bottom">
                Scene
              </th>
            </tr>
          </thead>
          <tbody className="divide-y divide-line">
            {sheet.scenes.map((scene, index) => (
              <tr key={index}>
                {hasTimes && (
                  <td className="py-2 print:py-0.5 pr-3 align-top">{scene.startsAt && formatTimeOn(scene.startsAt, sheet.startsAt)}</td>
                )}
                <td className="py-2 print:py-0.5 align-top">{sceneName(scene)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <table className="mt-6 w-full table-fixed text-left">
        <caption className="text-left text-lg font-bold">Who is called</caption>
        <thead>
          <tr className="border-b-2 border-ink">
            <th scope="col" className="w-24 py-1 pr-3 align-bottom sm:w-28">
              Time
            </th>
            <th scope="col" className="py-1 pr-3 align-bottom">
              Name
            </th>
            <th scope="col" className="py-1 align-bottom">
              As
            </th>
          </tr>
        </thead>
        <tbody className="divide-y divide-line">
          {sheet.people.map((person, index) => (
            <tr key={index}>
              <td className="py-2 print:py-0.5 pr-3 align-top font-semibold">{formatTimeOn(person.startsAt, sheet.startsAt)}</td>
              <td className="py-2 print:py-0.5 pr-3 align-top font-semibold">{person.name}</td>
              <td className="py-2 print:py-0.5 align-top">{jobOf(person)}</td>
            </tr>
          ))}
          {sheet.people.length === 0 && (
            <tr>
              <td colSpan={3} className="py-2 print:py-0.5">
                Nobody called yet
              </td>
            </tr>
          )}
        </tbody>
      </table>
    </article>
  )
}
