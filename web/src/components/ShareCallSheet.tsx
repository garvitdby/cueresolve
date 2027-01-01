import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { callSheetKey, shareText, sheetLink, type CallSheet, type EventCallSheet } from '../api/callSheets'
import { api } from '../api/client'
import { failure } from '../api/organizations'
import { Button } from './Button'
import { ConfirmDialog } from './ConfirmDialog'
import { CopyLink } from './CopyLink'

interface Props {
  organizationId: string
  sheet: CallSheet
  /** The ids of those that work now. */
  links: string[]
}

/** Makes links that open the sheet without an account. */
export function ShareCallSheet({ organizationId, sheet, links }: Props) {
  const queryClient = useQueryClient()
  const [asking, setAsking] = useState(false)
  const params = { path: { organizationId, eventId: sheet.eventId } }
  const queryKey = callSheetKey(organizationId, sheet.eventId)
  const refresh = () => queryClient.invalidateQueries({ queryKey })
  const share = useMutation({
    mutationFn: async () => {
      const { data, error } = await api.POST('/api/orgs/{organizationId}/events/{eventId}/call-sheet/links', { params })
      if (!data) throw failure(error, 'The link did not arrive. Please try again.')
      return data
    },
    // Uses the answer itself, so the link also shows if the connection drops right after.
    onSuccess: async ({ id }) => {
      await queryClient.cancelQueries({ queryKey })
      queryClient.setQueryData<EventCallSheet | null>(queryKey, (old) => old && { ...old, links: [...(old.links ?? []), id] })
    },
    onError: refresh,
  })
  const stop = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.DELETE('/api/orgs/{organizationId}/events/{eventId}/call-sheet/links', { params })
      if (!response.ok) throw failure(error, 'We could not confirm that sharing stopped. Please try again.')
    },
    onSuccess: () => {
      share.reset()
      setAsking(false)
    },
    onSettled: refresh,
  })
  // Hidden once sharing stopped, which can also happen on another device.
  const link = share.data && links.includes(share.data.id) && sheetLink(share.data.token)

  return (
    <section aria-labelledby="share" className="mt-8 max-w-prose print:hidden">
      <h2 id="share" className="text-xl font-bold">
        Share
      </h2>
      <p className="mt-2">
        Anyone with the link can read the sheet above without an account, with full names{sheet.note && ' and the note'}. It always
        shows the latest details, and stops working a day after the event.
      </p>
      {link && (
        <CopyLink key={link} label="Call sheet link" link={link}>
          <a
            href={`https://wa.me/?text=${encodeURIComponent(shareText(sheet, link))}`}
            target="_blank"
            rel="noreferrer"
            className="inline-flex min-h-11 items-center rounded border border-ink-soft px-4 font-semibold"
          >
            Send on WhatsApp
          </a>
        </CopyLink>
      )}
      {share.error && (
        <p role="alert" className="mt-3 font-semibold text-danger">
          {share.error.message}
        </p>
      )}
      <div className="mt-4 flex flex-wrap items-center gap-3">
        {!link && (
          <Button onClick={() => share.mutate()} disabled={share.isPending}>
            {share.isPending ? 'Making a link…' : 'Make a link'}
          </Button>
        )}
        {links.length > 0 && (
          <Button look="secondary" onClick={() => setAsking(true)}>
            Stop sharing
          </Button>
        )}
        <span role="status" className="text-ink-soft">
          {links.length > 0
            ? `${links.length === 1 ? '1 link works' : `${links.length} links work`} now.`
            : stop.isSuccess && 'The links no longer work.'}
        </span>
      </div>
      {asking && (
        <ConfirmDialog
          title="Stop sharing?"
          action="Stop sharing"
          isDanger
          isPending={stop.isPending}
          error={stop.error?.message}
          onConfirm={() => stop.mutate()}
          onClose={() => {
            stop.reset()
            setAsking(false)
          }}
        >
          <p>Every link you sent for this call sheet stops working. You can make a new one later.</p>
        </ConfirmDialog>
      )}
    </section>
  )
}
