import { Link, useParams } from 'react-router'
import { canManageInvites, roleNames, useOrganizations } from '../api/organizations'
import { useSession } from '../api/useSession'
import { Invites } from '../components/Invites'
import { LoadError } from '../components/LoadError'
import { Members } from '../components/Members'
import { SignIn } from '../components/SignIn'

export function Organization() {
  const { orgId = '' } = useParams()
  const session = useSession()
  const organizations = useOrganizations()

  if (session.isError) return <LoadError message="The server did not respond." onRetry={session.refetch} />
  if (session.data && !session.data.user) {
    return (
      <>
        <h1 className="mb-5 text-3xl font-bold">Sign in to see this organization</h1>
        <SignIn returnUrl={`/orgs/${orgId}`} />
      </>
    )
  }
  if (organizations.isError) return <LoadError message="This organization did not load." onRetry={organizations.refetch} />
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
      <h1 className="text-3xl font-bold break-words sm:text-4xl">{organization.name}</h1>
      <p className="mt-2 text-ink-soft">Your role: {roleNames[organization.role]}</p>
      <div className="mt-10 grid gap-12">
        <Members organizationId={orgId} role={organization.role} />
        {canManageInvites(organization.role) && (
          <Invites organizationId={orgId} organizationName={organization.name} role={organization.role} />
        )}
      </div>
    </div>
  )
}
