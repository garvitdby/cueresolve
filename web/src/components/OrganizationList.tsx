import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { api } from '../api/client'
import { failure, roleNames, useOrganizations } from '../api/organizations'
import { Button } from './Button'
import { LoadError } from './LoadError'

export function OrganizationList() {
  const { data, isError, refetch } = useOrganizations()

  if (isError && !data) return <LoadError message="Your organizations did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading your organizations…</p>
  return (
    <div className="grid gap-10 md:grid-cols-2">
      <section aria-labelledby="your-organizations">
        <h1 id="your-organizations" className="text-xl font-bold">
          Your organizations
        </h1>
        {data.length === 0 ? (
          <p className="mt-3 text-ink-soft">
            None yet. Create one for your group, or open the invite link someone sent you.
          </p>
        ) : (
          <ul className="mt-3 divide-y divide-line border-y border-line">
            {data.map((organization) => (
              <li key={organization.id}>
                <Link to={`/orgs/${organization.id}`} className="flex min-h-14 items-center justify-between gap-4 py-2">
                  <span className="min-w-0 font-semibold break-words text-cue underline underline-offset-4">
                    {organization.name}
                  </span>
                  <span className="shrink-0 text-ink-soft">{roleNames[organization.role]}</span>
                </Link>
              </li>
            ))}
          </ul>
        )}
      </section>
      <CreateOrganization />
    </div>
  )
}

function CreateOrganization() {
  const [name, setName] = useState('')
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const create = useMutation({
    mutationFn: async () => {
      const { data, error } = await api.POST('/api/orgs', { body: { name: name.trim() } })
      if (!data) throw failure(error, 'The organization was not created. Please try again.')
      return data
    },
    onSuccess: async ({ id }) => {
      await queryClient.invalidateQueries({ queryKey: ['organizations'] })
      navigate(`/orgs/${id}`)
    },
  })

  return (
    <section aria-labelledby="create-organization">
      <h2 id="create-organization" className="text-xl font-bold">
        Create an organization
      </h2>
      <form
        className="mt-3"
        onSubmit={(event) => {
          event.preventDefault()
          if (name.trim()) create.mutate()
        }}
      >
        <label htmlFor="organization-name" className="font-semibold">
          Name of your theatre group
        </label>
        <div className="mt-1 flex flex-wrap gap-3">
          <input
            id="organization-name"
            value={name}
            onChange={(event) => setName(event.target.value)}
            required
            maxLength={100}
            autoComplete="organization"
            className="field min-w-0 flex-1 basis-52"
          />
          <Button type="submit" disabled={create.isPending}>
            Create
          </Button>
        </div>
        {create.isError && (
          <p role="alert" className="mt-2 font-semibold text-danger">
            {create.error.message}
          </p>
        )}
      </form>
    </section>
  )
}
