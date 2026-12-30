import { roleNames, type Role } from '../api/organizations'
import { CopyLink } from './CopyLink'

export function NewLink({ link, role, organizationName }: { link: string; role: Role; organizationName: string }) {
  const message = `Join ${organizationName} on CueResolve as ${roleNames[role]}: ${link}`

  return (
    <CopyLink label={`New ${roleNames[role]} link`} link={link}>
      <a
        href={`https://wa.me/?text=${encodeURIComponent(message)}`}
        target="_blank"
        rel="noreferrer"
        className="inline-flex min-h-11 items-center rounded border border-ink-soft px-4 font-semibold"
      >
        Share on WhatsApp
      </a>
    </CopyLink>
  )
}
