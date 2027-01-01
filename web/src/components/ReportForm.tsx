import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from '../api/client'
import { setDraft, useDraft } from '../api/drafts'
import { failure } from '../api/organizations'
import { closestTo, editReport, endAfter, mergeEdits, reportKey, type EventReport, type ReportDetails, type ReportEdits } from '../api/reports'
import { formatTimeOn } from '../api/schedule'
import { Button } from './Button'

const texts = [
  { field: 'workDone', label: 'Work done', hint: 'Scenes rehearsed, blocking set, what comes next.' },
  { field: 'notes', label: 'General notes', hint: 'Anything else worth keeping.' },
  { field: 'incidents', label: 'Injuries and incidents', hint: 'Who, what, when, and what was done about it.' },
] as const

export function ReportForm({ organizationId, report }: { organizationId: string; report: EventReport }) {
  const draftKey = `report ${report.eventId}`
  const edits = useDraft<ReportEdits>(draftKey) ?? {}
  const queryClient = useQueryClient()
  const { shown, from, to, clashes } = mergeEdits(report.report, edits)
  const isChanged = Object.keys(edits).length > 0
  const edit = (field: keyof ReportDetails, value: string | null) =>
    setDraft<ReportEdits>(draftKey, (now) => editReport(now, report.report, field, value))
  const forget = (field: keyof ReportDetails) => edit(field, report.report[field])
  const keepMine = (field: keyof ReportDetails) =>
    setDraft<ReportEdits>(draftKey, (now) => now && { ...now, [field]: { from: report.report[field], to: now[field]!.to } })

  const save = useMutation({
    mutationFn: async (sent: ReportEdits) => {
      const { response, error } = await api.PUT('/api/orgs/{organizationId}/events/{eventId}/report', {
        params: { path: { organizationId, eventId: report.eventId } },
        // Only what differs is changed, and refused if it is no longer what the page showed.
        body: { from, to },
      })
      if (!response.ok) throw failure(error, 'The report was not saved. Please try again.')
      // What was typed while it was saving stays. The server trims what it stores.
      setDraft<ReportEdits>(draftKey, (now) => {
        const left = Object.entries(now ?? {}).flatMap(([field, value]) => {
          const saved = sent[field as keyof ReportDetails]
          return saved?.to === value.to ? [] : [[field, saved ? { from: saved.to?.trim() || null, to: value.to } : value]]
        })
        return left.length > 0 ? Object.fromEntries(left) : undefined
      })
    },
    // Also after a refusal, which means that someone else changed it.
    onSettled: () => queryClient.invalidateQueries({ queryKey: reportKey(organizationId, report.eventId) }),
  })

  const clash = (field: keyof ReportDetails) => {
    if (!clashes.includes(field) || save.isPending) return null
    const theirs = report.report[field]
    const isTime = field === 'startedAt' || field === 'endedAt'
    return (
      <div role="alert" className="mt-2 border-l-8 border-tape-yellow bg-sheet p-3">
        <p className="font-semibold">{theirs ? 'Someone else changed this meanwhile to:' : 'Someone else emptied this meanwhile.'}</p>
        {theirs && <p className="break-words whitespace-pre-line">{isTime ? formatTimeOn(theirs, report.startsAt) : theirs}</p>}
        <div className="mt-2 flex flex-wrap gap-3">
          <Button look="secondary" onClick={() => keepMine(field)}>
            Keep mine instead
          </Button>
          <Button look="secondary" onClick={() => forget(field)}>
            Use theirs
          </Button>
        </div>
      </div>
    )
  }

  const time = (field: 'startedAt' | 'endedAt', label: string, toWall: (time: string) => string) => (
    <div>
      <label className="font-semibold">
        {label}
        <input
          type="time"
          value={shown[field]?.slice(11, 16) ?? ''}
          disabled={!report.isOpen}
          onChange={(event) => edit(field, event.target.value ? toWall(event.target.value) : null)}
          className="field mt-1 block w-36 font-normal"
        />
      </label>
      {clash(field)}
    </div>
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
          {time('startedAt', 'Actual start', (clock) => closestTo(report.startsAt, clock))}
          {time('endedAt', 'Actual end', (clock) => endAfter(shown.startedAt ?? report.startsAt, clock))}
        </div>
        {texts.map(({ field, label, hint }) => (
          <div key={field}>
            <label className="font-semibold">
              {label}
              <textarea
                value={shown[field] ?? ''}
                disabled={!report.isOpen}
                onChange={(event) => edit(field, event.target.value)}
                maxLength={5000}
                rows={4}
                aria-describedby={`${field}-hint`}
                className="field mt-1 w-full py-2 font-normal"
              />
            </label>
            <p id={`${field}-hint`} className="text-ink-soft">
              {hint}
            </p>
            {clash(field)}
          </div>
        ))}
        {save.isError && clashes.length === 0 && (
          <p role="alert" className="font-semibold text-danger">
            {save.error.message}
          </p>
        )}
        {report.isOpen && (
          <div className="flex flex-wrap items-center gap-3">
            <Button type="submit" disabled={save.isPending || !isChanged || clashes.length > 0}>
              Save report
            </Button>
            <span role="status" className="text-ink-soft">
              {save.isPaused
                ? 'No connection. Not saved yet, so keep this page open.'
                : save.isPending
                  ? 'Saving…'
                  : clashes.length > 0
                    ? 'Choose which text to keep before you save.'
                    : isChanged
                      ? 'Not saved yet'
                      : save.isSuccess && 'Saved'}
            </span>
          </div>
        )}
      </form>
    </section>
  )
}
