import { useEffect, useRef, type ReactNode } from 'react'
import { Link } from 'react-router'
import { describeItem, photoUrl, type Item } from '../api/inventory'

/** The item whose label was read. It takes the focus, so that screen readers say what was found. */
export function FoundItem({ organizationId, item, children }: { organizationId: string; item: Item; children: ReactNode }) {
  const heading = useRef<HTMLHeadingElement>(null)
  useEffect(() => heading.current?.focus(), [])
  return (
    <div>
      <div className="flex items-start gap-4">
        {item.photoId && (
          <img
            src={photoUrl(organizationId, item.photoId, 'thumbnail')}
            alt=""
            width={64}
            height={64}
            className="size-16 shrink-0 rounded border border-line object-cover"
          />
        )}
        <div className="min-w-0">
          <h3 ref={heading} tabIndex={-1} className="text-2xl font-bold break-words">
            {item.name}
          </h3>
          <p className="break-words text-ink-soft">{[item.code, describeItem(item)].filter(Boolean).join(' · ')}</p>
          <Link to={`/orgs/${organizationId}/inventory/${item.id}`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
            Open the item’s page
          </Link>
        </div>
      </div>
      {children}
    </div>
  )
}
