import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { closestTo, reportKey, type EventReport, type ReportDetails } from '../api/reports'
import { Button } from './Button'

const texts = [
  { field: 'workDone', label: 'Work done', hint: 'Scenes rehearsed, blocking set, what comes next.' },
  { field: 'notes', label: 'General notes', hint: 'Anything else worth keeping.' },
  { field: 'incidents', label: 'Injuries and incidents', hint: 'Who, what, when, and what was done about it.' },
] as const

/** What was typed and not saved yet. The rest follows the server, so other people's changes show up around it. */
type Edits = Partial<ReportDetails>

export function ReportForm({ organizationId, report }: { organizationId: string; report: EventReport }) {
  const [edits, setEdits] = useState<Edits>({})
  const queryClient = useQueryClient()
  const shown = { ...report.report, ...edits }
  const isChanged = (Object.keys(edits) as (keyof ReportDetails)[]).some((field) => (edits[field] || null) !== report.report[field])
  const save = useMutation({
    mutationFn: async (sent: Edits) => {
      const { response, error } = await api.PUT('/api/orgs/{organizationId}/events/{eventId}/report', {
        params: { path: { organizationId, eventId: report.eventId } },
        // Only what differs is changed, so this cannot undo what someone else changed meanwhile.
        body: { from: report.report, to: { ...report.report, ...sent } },
      })
      if (!response.ok) throw failure(error, 'The report was not saved. Please try again.')
      await queryClient.invalidateQueries({ queryKey: reportKey(organizationId, report.eventId) })
    },
    // What was typed while it was saving stays.
    onSuccess: (_, sent) =>
      setEdits((now) =>
        Object.fromEntries(Object.entries(now).filter(([field, value]) => value !== sent[field as keyof ReportDetails])),
      ),
  })

  useEffect(() => {
    if (!isChanged) return
    const warn = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [isChanged])

  const time = (field: 'startedAt' | 'endedAt', label: string, planned: string) => (
    <label className="font-semibold">
      {label}
      <input
        type="time"
        value={shown[field]?.slice(11, 16) ?? ''}
        disabled={!report.isOpen}
        onChange={(event) => setEdits({ ...edits, [field]: event.target.value ? closestTo(planned, event.target.value) : null })}
        className="field mt-1 block w-36 font-normal"
      />
    </label>
  )

  return (
    <section aria-labelledby="report">
      <h3 id="report" className="text-xl font-bold">
        Report
      </h3>
      <form
        className="mt-3 grid max-w-prose gap-4"
        onSubmit={(event) => {
          event.preventDefault()
          save.mutate(edits)
        }}
      >
        <div className="flex flex-wrap gap-4">
          {time('startedAt', 'Actual start', report.startsAt)}
          {time('endedAt', 'Actual end', report.endsAt)}
        </div>
        {texts.map(({ field, label, hint }) => (
          <div key={field}>
            <label className="font-semibold">
              {label}
              <textarea
                value={shown[field] ?? ''}
                disabled={!report.isOpen}
                onChange={(event) => setEdits({ ...edits, [field]: event.target.value })}
                maxLength={5000}
                rows={4}
                aria-describedby={`${field}-hint`}
                className="field mt-1 w-full py-2 font-normal"
              />
            </label>
            <p id={`${field}-hint`} className="text-ink-soft">
              {hint}
            </p>
          </div>
        ))}
        {save.isError && (
          <p role="alert" className="font-semibold text-danger">
            {save.error.message}
          </p>
        )}
        {report.isOpen && (
          <div className="flex flex-wrap items-center gap-3">
            <Button type="submit" disabled={save.isPending || !isChanged}>
              Save report
            </Button>
            <span role="status" className="text-ink-soft">
              {save.isPending ? 'Saving…' : isChanged ? 'Not saved yet' : save.isSuccess && 'Saved'}
            </span>
          </div>
        )}
      </form>
    </section>
  )
}
