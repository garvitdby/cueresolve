import { useState } from 'react'
import { Link, useOutletContext } from 'react-router'
import { useItems } from '../api/inventory'
import { canLendItems } from '../api/lending'
import { Button } from '../components/Button'
import { FoundItem } from '../components/FoundItem'
import { ItemFinder } from '../components/ItemFinder'
import { ItemLending } from '../components/ItemLending'
import { LoadError } from '../components/LoadError'
import type { CurrentOrganization } from './Organization'

/** For lending and taking back one thing after another. */
export function ScanItem() {
  const organization = useOutletContext<CurrentOrganization>()
  const { id, role } = organization
  const { data, isError, refetch } = useItems(id)
  const [itemId, setItemId] = useState<string>()
  const item = data?.find((one) => one.id === itemId)

  return (
    <section aria-labelledby="scan">
      <Link to={`/orgs/${id}/inventory`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
        Back to the inventory
      </Link>
      <h2 id="scan" className="mt-2 mb-4 text-xl font-bold">
        {canLendItems(role) ? 'Scan to lend or take back' : 'Scan a label'}
      </h2>
      {isError && !data && <LoadError message="The inventory did not load." onRetry={refetch} />}
      {!data && !isError && <p role="status">Loading the inventory…</p>}
      {data && <ItemFinder organizationId={id} items={data} isHidden={!!item} onFound={(found) => setItemId(found.id)} />}
      {item && (
        <FoundItem key={item.id} organizationId={id} item={item}>
          {item.isRetired && <p className="mt-1 font-semibold">Retired: no longer used, kept for its history.</p>}
          <ItemLending organization={organization} item={item} />
          <Button onClick={() => setItemId(undefined)} className="mt-8">
            Scan the next one
          </Button>
        </FoundItem>
      )}
    </section>
  )
}
