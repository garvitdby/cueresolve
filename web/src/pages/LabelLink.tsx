import { Link, Navigate, useOutletContext, useParams } from 'react-router'
import { useItems } from '../api/inventory'
import { findByCode, organizationIdOf } from '../api/labels'
import { LoadError } from '../components/LoadError'
import { NotFound } from './NotFound'
import type { CurrentOrganization } from './Organization'

/** The short address on a label. */
export function LabelLink() {
  const { compactId = '', code = '' } = useParams()
  const organizationId = organizationIdOf(compactId)
  return organizationId ? <Navigate to={`/orgs/${organizationId}/inventory/label/${code.toUpperCase()}`} replace /> : <NotFound />
}

/** The same inside the organization, where people are asked to sign in first if they have to. */
export function LabelledItem() {
  const { id } = useOutletContext<CurrentOrganization>()
  const { code = '' } = useParams()
  const { data, isError, refetch } = useItems(id)
  if (isError && !data) return <LoadError message="The item did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading the item…</p>
  const item = findByCode(data, code)
  if (item) return <Navigate to={`/orgs/${id}/inventory/${item.id}`} replace />
  return (
    <>
      <Link to={`/orgs/${id}/inventory`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
        Back to the inventory
      </Link>
      <h2 className="mt-2 text-xl font-bold">No item has the code {code.toUpperCase()}</h2>
      <p className="mt-2">It was probably deleted. The label can go.</p>
    </>
  )
}
