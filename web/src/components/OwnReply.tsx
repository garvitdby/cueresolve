import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { replyNames, type CallReply } from '../api/callSheets'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { formatTimeOn, type ScheduledEvent } from '../api/schedule'

/** Asks the person who is signed in whether they come. Nothing when they are not called. */
export function OwnReply({ organizationId, event }: { organizationId: string; event: ScheduledEvent }) {
  const queryClient = useQueryClient()
  const you = event.called.find(({ isYou }) => isYou)
  const [answered, setAnswered] = useState<{ event: ScheduledEvent; reply: CallReply }>()
  const save = useMutation({
    mutationFn: async (reply: CallReply) => {
      const { response, error } = await api.PUT('/api/orgs/{organizationId}/events/{eventId}/my-reply', {
        params: { path: { organizationId, eventId: event.id } },
        // What this page showed, so nobody agrees to a time they have not seen.
        body: { reply, startsAt: you!.startsAt, endsAt: event.endsAt, venueId: event.venueId },
      })
      if (!response.ok) throw failure(error, 'Your answer was not saved. Please try again.')
    },
    onSuccess: (_, reply) => setAnswered({ event, reply }),
    // Also after a refusal, which means that something changed.
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] }),
  })
  if (!you) return null
  // A dialog keeps showing the event it was opened with. Once there is a newer one, that is right.
  const reply = answered?.event === event ? answered.reply : you.reply

  if (!event.acceptsReplies) return reply ? <p>You answered: {replyNames[reply].toLowerCase()}.</p> : null
  return (
    <fieldset>
      <legend className="font-semibold">You are called at {formatTimeOn(you.startsAt, event.startsAt)}. Are you coming?</legend>
      <div className="mt-2 flex flex-wrap gap-3">
        {(['Confirmed', 'Declined'] as const).map((option) => (
          <button
            key={option}
            type="button"
            aria-pressed={reply === option}
            disabled={save.isPending}
            onClick={() => save.mutate(option)}
            className={`min-h-11 rounded border px-4 font-semibold disabled:opacity-60 ${
              reply !== option
                ? 'border-ink-soft bg-sheet'
                : option === 'Confirmed'
                  ? 'border-tape-green bg-tape-green text-white'
                  : 'border-danger bg-danger text-white'
            }`}
          >
            {option === 'Confirmed' ? 'I’m coming' : 'I can’t come'}
          </button>
        ))}
      </div>
      <p role="status" className="mt-2 text-ink-soft empty:hidden">
        {save.isPending
          ? 'Saving…'
          : save.isSuccess &&
            reply === save.variables &&
            (reply === 'Declined' ? 'Saved. Tell your stage manager why, so they can plan around it.' : 'Saved. See you there.')}
      </p>
      {save.isError && (
        <p role="alert" className="mt-2 font-semibold text-danger">
          {save.error.message}
        </p>
      )}
    </fieldset>
  )
}
