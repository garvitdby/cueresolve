import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { useEventCheck, type RepeatedEvents } from '../api/repeat'
import { describeConflict, formatDay, formatTimes } from '../api/schedule'
import { Button } from './Button'
import { Dialog } from './Dialog'
import { LoadError } from './LoadError'
import { OverrideReason } from './ConflictOverride'

export interface RepeatChoices {
  /** Days, so they stay unticked when the time changes. */
  skipped: string[]
  reason: string
}

interface Props {
  organizationId: string
  events: Omit<RepeatedEvents, 'times' | 'overrideReason'>
  times: { startsAt: string; endsAt: string }[]
  /** Kept by the form, so going back loses nothing. */
  choices: RepeatChoices
  onChoices: (choices: RepeatChoices) => void
  onBack: () => void
  onClose: () => void
}

/** Every date of a repeating event and what stands in its way, to choose from before saving. */
export function RepeatPreview({ organizationId, events, times, choices, onChoices, onBack, onClose }: Props) {
  const check = useEventCheck(organizationId, { ...events, times })
  const { skipped, reason } = choices
  const isSkipped = (startsAt: string) => skipped.includes(startsAt.slice(0, 10))
  const queryClient = useQueryClient()

  const dates = check.data ?? []
  const chosen = dates.filter(({ startsAt, problem }) => !problem && !isSkipped(startsAt))
  const needsReason = chosen.some(({ conflicts }) => conflicts.length > 0)

  const save = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.POST('/api/orgs/{organizationId}/events/batch', {
        params: { path: { organizationId } },
        body: {
          ...events,
          times: chosen.map(({ startsAt, endsAt, conflictsSeen }) => ({ startsAt, endsAt, conflictsSeen })),
          overrideReason: needsReason ? reason : null,
        },
      }).catch(() => {
        throw new Error('The connection was lost, so the events may have been saved. Trying again will not save them twice.')
      })
      if (!response.ok) throw failure(error, 'The events were not saved. Please try again.')
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
      onClose()
    },
    // Something changed since the check, or the answer got lost, so show how it is now.
    onError: async () => {
      await Promise.all([check.refetch(), queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })])
    },
  })

  return (
    <Dialog title="Check the dates" onClose={onClose}>
      {check.isError && <LoadError message={check.error.message} onRetry={check.refetch} />}
      {check.isPending && <p className="mt-4">Checking the dates…</p>}
      <form
        className="mt-4 grid gap-4"
        onSubmit={(submitted) => {
          submitted.preventDefault()
          save.mutate()
        }}
      >
        {check.data && (
          <>
            <div>
              <p>{formatTimes(times[0])}</p>
              <p role="status" className="text-ink-soft">
                {chosen.length} of {dates.length} {dates.length === 1 ? 'date' : 'dates'} chosen
              </p>
            </div>
            <ul className="divide-y divide-line border-y border-line">
              {dates.map(({ startsAt, problem, conflicts }) => (
                <li key={startsAt} className="py-1">
                  <label className="flex min-h-11 items-center gap-3">
                    <input
                      type="checkbox"
                      checked={!problem && !isSkipped(startsAt)}
                      disabled={problem !== null}
                      onChange={(change) =>
                        onChoices({
                          reason,
                          skipped: change.target.checked
                            ? skipped.filter((day) => day !== startsAt.slice(0, 10))
                            : [...skipped, startsAt.slice(0, 10)],
                        })
                      }
                      aria-describedby={problem || conflicts.length > 0 ? `about-${startsAt}` : undefined}
                      className="size-5 shrink-0 accent-cue"
                    />
                    {formatDay(startsAt)}
                  </label>
                  {(problem || conflicts.length > 0) && (
                    <div id={`about-${startsAt}`} className="pb-2 pl-8 break-words text-danger">
                      {problem && <p>{problem}</p>}
                      {conflicts.map((conflict, index) => (
                        <p key={index}>{describeConflict(conflict)}</p>
                      ))}
                    </div>
                  )}
                </li>
              ))}
            </ul>
          </>
        )}
        {needsReason && (
          <div className="grid gap-3 border-l-4 border-danger pl-4">
            <p>Untick the dates when someone is not free, or give a reason to keep them.</p>
            <OverrideReason reason={reason} onReason={(changed) => onChoices({ skipped, reason: changed })} />
          </div>
        )}
        {save.isError && (
          <p role="alert" className="font-semibold break-words text-danger">
            {save.error.message}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button look="secondary" onClick={onBack} disabled={save.isPending}>
            Back
          </Button>
          <Button type="submit" disabled={chosen.length === 0 || check.isFetching || check.isError || save.isPending}>
            {chosen.length === 1 ? 'Schedule 1 event' : `Schedule ${chosen.length} events`}
          </Button>
        </div>
      </form>
    </Dialog>
  )
}
