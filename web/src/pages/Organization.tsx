import { Link, NavLink, Outlet, useLocation, useOutletContext, useParams } from 'react-router'
import { canManageInvites, roleNames, useOrganizations, type Role } from '../api/organizations'
import { useSession } from '../api/useSession'
import { Invites } from '../components/Invites'
import { LoadError } from '../components/LoadError'
import { Members } from '../components/Members'
import { SignIn } from '../components/SignIn'

export interface CurrentOrganization {
  id: string
  name: string
  role: Role
  timeZone: string
}

/** Tabs and access for every page inside one organization. */
export function Organization() {
  const { orgId = '' } = useParams()
  const { pathname } = useLocation()
  const session = useSession()
  const organizations = useOrganizations()

  // A failed refresh keeps the page, and with it any form that is open.
  if (session.isError && !session.data) return <LoadError message="The server did not respond." onRetry={session.refetch} />
  if (session.data && !session.data.user) {
    return (
      <>
        <h1 className="mb-5 text-3xl font-bold">Sign in to see this organization</h1>
        <SignIn returnUrl={pathname} />
      </>
    )
  }
  if (organizations.isError && !organizations.data) {
    return <LoadError message="This organization did not load." onRetry={organizations.refetch} />
  }
  if (!organizations.data) return <p role="status">Loading…</p>

  const organization = organizations.data.find(({ id }) => id === orgId)
  if (!organization) {
    return (
      <>
        <h1 className="text-3xl font-bold">You do not have access to this organization</h1>
        <p className="mt-3">
          Ask one of its admins for an invite link, or{' '}
          <Link to="/" className="text-cue underline">
            go to your organizations
          </Link>
          .
        </p>
      </>
    )
  }
  return (
    // The key drops half-filled forms and a shown link when switching to another organization.
    <div key={orgId}>
      <h1 className="text-3xl font-bold break-words sm:text-4xl print:hidden">{organization.name}</h1>
      <p className="mt-2 text-ink-soft print:hidden">Your role: {roleNames[organization.role]}</p>
      <nav aria-label="Organization" className="mt-6 flex flex-wrap gap-x-4 border-b border-line sm:gap-x-6 print:hidden">
        {[
          { to: `/orgs/${orgId}`, label: 'Overview', end: true },
          { to: `/orgs/${orgId}/productions`, label: 'Productions', end: false },
          { to: `/orgs/${orgId}/calendar`, label: 'Calendar', end: false },
          { to: `/orgs/${orgId}/inventory`, label: 'Inventory', end: false },
          { to: `/orgs/${orgId}/people`, label: 'People', end: false },
          { to: `/orgs/${orgId}/contacts`, label: 'Contacts', end: false },
        ].map(({ to, label, end }) => (
          <NavLink
            key={to}
            to={to}
            end={end}
            className="flex min-h-11 items-center border-b-4 border-transparent font-semibold text-ink-soft aria-[current=page]:border-cue aria-[current=page]:text-ink"
          >
            {label}
          </NavLink>
        ))}
      </nav>
      <div className="mt-8 print:mt-0">
        <Outlet context={organization satisfies CurrentOrganization} />
      </div>
    </div>
  )
}

export function People() {
  const { id, name, role } = useOutletContext<CurrentOrganization>()
  return (
    <div className="grid gap-12">
      <Members organizationId={id} role={role} />
      {canManageInvites(role) && <Invites organizationId={id} organizationName={name} role={role} />}
    </div>
  )
}
