import { useState } from 'react'
import { api } from '../api/client'
import type { Item } from '../api/inventory'
import { splitProductions, useProductions } from '../api/productions'
import { wallNow } from '../api/schedule'
import type { CurrentOrganization } from '../pages/Organization'
import { ClaimConflicts } from './ClaimConflicts'
import { CountField } from './CountField'
import { ProductionSelect } from './ProductionSelect'
import { SavingForm } from './SavingForm'
import { useClaim } from './useClaim'

interface Props {
  organization: CurrentOrganization
  item: Item
  onClose: () => void
}

export function ReserveForm({ organization: { id: organizationId, timeZone }, item, onClose }: Props) {
  const [to, setTo] = useState({ count: 1, productionId: '', fromDay: '', toDay: '' })
  const productions = useProductions(organizationId)
  const today = wallNow(timeZone).slice(0, 10)
  const { save, conflicts, forget } = useClaim(organizationId, onClose, (id, acceptedConflicts) =>
    api.POST('/api/orgs/{organizationId}/inventory/{itemId}/reservations', {
      params: { path: { organizationId, itemId: item.id } },
      body: { id, ...to, acceptedConflicts },
    }),
  )
  const change = (changes: Partial<typeof to>) => {
    setTo((now) => ({ ...now, ...changes }))
    forget()
  }

  return (
    <SavingForm title={`Reserve ${item.name}`} save={save} action={conflicts.length > 0 ? 'Reserve anyway' : 'Reserve'}>
      <ProductionSelect
        label="For which production"
        none="Choose one"
        value={to.productionId}
        onChange={(productionId) => change({ productionId })}
        productions={productions.data && splitProductions(productions.data).current}
        required
      />
      <CountField label="How many" value={to.count} max={item.count} onChange={(count) => change({ count })} />
      <div className="grid gap-4 sm:grid-cols-2">
        <label className="min-w-0 font-semibold">
          First day
          <input
            type="date"
            required
            value={to.fromDay}
            min={today}
            max="9999-12-31"
            onChange={(event) => change({ fromDay: event.target.value })}
            className="field mt-1 w-full font-normal"
          />
        </label>
        <label className="min-w-0 font-semibold">
          Last day
          <input
            type="date"
            required
            value={to.toDay}
            min={to.fromDay || today}
            max="9999-12-31"
            onChange={(event) => change({ toDay: event.target.value })}
            className="field mt-1 w-full font-normal"
          />
        </label>
      </div>
      <ClaimConflicts conflicts={conflicts} />
    </SavingForm>
  )
}
