import { useState } from 'react'
import { roleNames, type Role } from '../api/organizations'
import { Button } from './Button'

export function NewLink({ link, role, organizationName }: { link: string; role: Role; organizationName: string }) {
  const [copied, setCopied] = useState<'yes' | 'failed'>()
  const message = `Join ${organizationName} on CueResolve as ${roleNames[role]}: ${link}`

  return (
    <div className="mt-5 border-l-8 border-tape-green bg-sheet p-4">
      <label className="font-semibold">
        New {roleNames[role]} link
        <input readOnly value={link} onFocus={(event) => event.target.select()} className="field mt-1 w-full font-normal" />
      </label>
      <p className="mt-2 text-ink-soft">Copy it now. For safety, it is not shown again.</p>
      <div className="mt-3 flex flex-wrap items-center gap-3">
        <Button
          onClick={() =>
            navigator.clipboard.writeText(link).then(
              () => setCopied('yes'),
              () => setCopied('failed'),
            )
          }
        >
          Copy link
        </Button>
        <a
          href={`https://wa.me/?text=${encodeURIComponent(message)}`}
          target="_blank"
          rel="noreferrer"
          className="inline-flex min-h-11 items-center rounded border border-ink-soft px-4 font-semibold"
        >
          Share on WhatsApp
        </a>
        <span role="status">
          {copied === 'yes' && 'Copied'}
          {copied === 'failed' && 'Select the link above and copy it by hand.'}
        </span>
      </div>
    </div>
  )
}
