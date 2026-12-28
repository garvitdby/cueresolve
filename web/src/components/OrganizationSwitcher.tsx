import { useMatch, useNavigate } from 'react-router'
import { useOrganizations } from '../api/organizations'

/** The address decides the current organization, so two tabs can show two groups. */
export function OrganizationSwitcher() {
  const current = useMatch('/orgs/:orgId/*')?.params.orgId
  const { data } = useOrganizations()
  const navigate = useNavigate()

  if (!current || !data?.some((organization) => organization.id === current)) return null
  return (
    <select
      aria-label="Organization"
      value={current}
      onChange={(event) => navigate(event.target.value ? `/orgs/${event.target.value}` : '/')}
      className="min-h-11 max-w-60 min-w-44 flex-1 truncate rounded border border-white/50 bg-ink px-2 text-base text-white focus-visible:outline-white"
    >
      {data.map((organization) => (
        <option key={organization.id} value={organization.id}>
          {organization.name}
        </option>
      ))}
      <option value="">All organizations…</option>
    </select>
  )
}
