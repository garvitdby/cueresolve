import { useMutation, useQueryClient } from '@tanstack/react-query'
import { countReplies, replyNames, type CallReply } from '../api/callSheets'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import type { ScheduledEvent } from '../api/schedule'

/** Who is coming, for people who manage the schedule. They can answer for someone without an account. */
export function Replies({ organizationId, event }: { organizationId: string; event: ScheduledEvent }) {
  const queryClient = useQueryClient()
  const save = useMutation({
    mutationFn: async ({ contactId, reply, startsAt }: { contactId: string; reply: CallReply | null; startsAt: string }) => {
      const { response, error } = await api.PUT('/api/orgs/{organizationId}/events/{eventId}/calls/{contactId}/reply', {
        params: { path: { organizationId, eventId: event.id, contactId } },
        // What this page showed, so nobody is put down for a time they did not agree to.
        body: { reply, startsAt, endsAt: event.endsAt, venueId: event.venueId },
      })
      if (!response.ok) throw failure(error, 'The answer was not saved. Please try again.')
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] }),
  })

  return (
    <section aria-labelledby="answers" className="mt-8 max-w-prose print:hidden">
      <h2 id="answers" className="text-xl font-bold">
        Answers
      </h2>
      <p role="status" className="mt-2">
        {countReplies(event.called)}
      </p>
      <p className="mt-2 text-ink-soft">
        Only people who manage the schedule see these. An answer is cleared when the time or the place changes.
      </p>
      {save.isError && (
        <p role="alert" className="mt-2 font-semibold text-danger">
          {save.error.message}
        </p>
      )}
      <ul className="mt-3 divide-y divide-line border-y border-line">
        {event.called.map(({ contactId, name, reply, startsAt }) => {
          const shown = save.isPending && save.variables.contactId === contactId ? save.variables.reply : reply
          return (
            contactId && (
              <li key={contactId}>
                <label className="flex items-center gap-3 py-2">
                  <span className="min-w-0 grow break-words">{name}</span>
                  <select
                    value={shown ?? ''}
                    disabled={!event.acceptsReplies || save.isPending}
                    onChange={(change) => save.mutate({ contactId, startsAt, reply: (change.target.value || null) as CallReply | null })}
                    className="field shrink-0"
                  >
                    <option value="">Not answered</option>
                    {Object.entries(replyNames).map(([value, label]) => (
                      <option key={value} value={value}>
                        {label}
                      </option>
                    ))}
                  </select>
                </label>
              </li>
            )
          )
        })}
      </ul>
    </section>
  )
}
