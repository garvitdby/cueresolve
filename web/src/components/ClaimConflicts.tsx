import { describeClaim, type Claim } from '../api/lending'

export function ClaimConflicts({ conflicts }: { conflicts: Claim[] }) {
  if (conflicts.length === 0) return null
  return (
    <div role="alert" className="border-l-4 border-danger pl-4 break-words">
      <p className="font-semibold text-danger">There are not enough for everyone on these days.</p>
      <ul className="mt-1 list-disc pl-5">
        {conflicts.map((conflict) => (
          <li key={conflict.id}>{describeClaim(conflict)}</li>
        ))}
      </ul>
    </div>
  )
}
