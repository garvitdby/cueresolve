import { Link } from 'react-router'
import { formatRun, statusNames, type Production } from '../api/productions'

export function ProductionList({ organizationId, productions }: { organizationId: string; productions: Production[] }) {
  return (
    <ul className="mt-3 divide-y divide-line border-y border-line">
      {productions.map((production) => (
        <li key={production.id} className="py-3">
          <Link
            to={`/orgs/${organizationId}/productions/${production.id}`}
            className="inline-flex min-h-11 max-w-full items-center text-lg font-semibold text-cue underline underline-offset-4"
          >
            <span className="min-w-0 break-words">{production.title}</span>
          </Link>
          <p className="text-ink-soft">
            {statusNames[production.status]}, {formatRun(production)}
          </p>
          {production.isYours && <p className="font-semibold text-tape-green">You’re in this</p>}
        </li>
      ))}
    </ul>
  )
}
