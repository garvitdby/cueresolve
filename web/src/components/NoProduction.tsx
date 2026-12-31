import { Link } from 'react-router'

export function NoProduction({ organizationId }: { organizationId: string }) {
  return (
    <>
      <h2 className="text-xl font-bold">This production does not exist</h2>
      <p className="mt-3">
        It may have been deleted.{' '}
        <Link to={`/orgs/${organizationId}/productions`} className="text-cue underline underline-offset-4">
          See all productions
        </Link>
        .
      </p>
    </>
  )
}
