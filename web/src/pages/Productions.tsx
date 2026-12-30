import { useState } from 'react'
import { useOutletContext } from 'react-router'
import { canManageProductions, splitProductions, useProductions } from '../api/productions'
import { Button } from '../components/Button'
import { LoadError } from '../components/LoadError'
import { ProductionForm } from '../components/ProductionForm'
import { ProductionList } from '../components/ProductionList'
import type { CurrentOrganization } from './Organization'

export function Productions() {
  const { id, role } = useOutletContext<CurrentOrganization>()
  const { data, isError, refetch } = useProductions(id)
  const [isAdding, setIsAdding] = useState(false)
  const isManager = canManageProductions(role)

  if (isError && !data) return <LoadError message="The productions did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading productions…</p>

  const { current, past } = splitProductions(data)
  return (
    <div className="grid gap-10">
      <section aria-labelledby="productions">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <h2 id="productions" className="text-xl font-bold">
            Productions
          </h2>
          {isManager && <Button onClick={() => setIsAdding(true)}>New production</Button>}
        </div>
        {current.length > 0 ? (
          <ProductionList organizationId={id} productions={current} />
        ) : (
          <p className="mt-3">
            {isManager
              ? 'Nothing is in the works. Create a production to start building its team.'
              : 'Nothing is in the works yet. Productions appear here when an admin or production manager creates one.'}
          </p>
        )}
      </section>
      {past.length > 0 && (
        <section aria-labelledby="past-productions">
          <h2 id="past-productions" className="text-xl font-bold">
            Finished and cancelled
          </h2>
          <ProductionList organizationId={id} productions={past} />
        </section>
      )}
      {isAdding && <ProductionForm organizationId={id} onClose={() => setIsAdding(false)} />}
    </div>
  )
}
