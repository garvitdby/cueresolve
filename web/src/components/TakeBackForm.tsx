import { useState } from 'react'
import { api } from '../api/client'
import { conditionNames, inventoryKey, type ItemCondition } from '../api/inventory'
import { describeBorrower, type Loan } from '../api/lending'
import { CountField } from './CountField'
import { SavingForm } from './SavingForm'
import { useSave } from './useSave'

interface Props {
  organizationId: string
  item: { id: string; name: string }
  loan: Loan
  onClose: () => void
}

export function TakeBackForm({ organizationId, item, loan: shown, onClose }: Props) {
  // As it was when the form opened. The server refuses when someone took some of it back since.
  const [loan] = useState(shown)
  const [back, setBack] = useState(loan.count)
  const [lost, setLost] = useState(0)
  const [condition, setCondition] = useState<ItemCondition>(loan.condition ?? 'Good')
  const [note, setNote] = useState('')
  const save = useSave(inventoryKey(organizationId), onClose, () =>
    api.POST('/api/orgs/{organizationId}/inventory/{itemId}/loans/{loanId}/return', {
      params: { path: { organizationId, itemId: item.id, loanId: loan.id } },
      body: { out: loan.count, back, lost, condition, note },
    }),
  )
  const left = loan.count - back - lost
  const isPossible = left >= 0 && back + lost > 0

  return (
    <SavingForm title={`Take back ${item.name}`} save={save} canSave={isPossible}>
      <p className="break-words">
        {loan.count} out{describeBorrower(loan) && ` with ${describeBorrower(loan)}`}
      </p>
      <div className="grid grid-cols-2 items-end gap-4">
        <CountField
          label="Came back"
          value={back}
          min={0}
          max={loan.count}
          onChange={(count) => {
            setBack(count)
            // With one piece it is either or.
            if (loan.count === 1) setLost(count === 0 ? 1 : 0)
          }}
        />
        <CountField
          label="Lost or broken"
          value={lost}
          min={0}
          max={loan.count}
          onChange={(count) => {
            setLost(count)
            // Most of the time everything else is back.
            if (count >= 0 && count <= loan.count && left === 0) setBack(loan.count - count)
          }}
        />
      </div>
      <p role="status" className={left < 0 ? 'font-semibold text-danger' : 'text-ink-soft'}>
        {left < 0 && `Only ${loan.count} went out.`}
        {left > 0 && `${left} ${left === 1 ? 'stays' : 'stay'} out.`}
        {left === 0 && 'Nothing stays out.'}
        {lost > 0 && ' Lost or broken ones are taken off the count for good.'}
      </p>
      {back > 0 && (
        <label className="font-semibold">
          Condition
          <select
            value={condition}
            onChange={(event) => setCondition(event.target.value as ItemCondition)}
            className="field mt-1 w-full font-normal"
          >
            {Object.entries(conditionNames).map(([value, name]) => (
              <option key={value} value={value}>
                {name}
              </option>
            ))}
          </select>
        </label>
      )}
      <label className="font-semibold">
        Note (optional)
        <textarea
          value={note}
          onChange={(event) => setNote(event.target.value)}
          maxLength={500}
          rows={2}
          className="field mt-1 w-full py-2 font-normal"
        />
      </label>
    </SavingForm>
  )
}
