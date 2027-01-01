import { useState } from 'react'
import { api } from '../api/client'
import { useContacts } from '../api/contacts'
import { conditionNames, type Item } from '../api/inventory'
import { canViewContacts } from '../api/organizations'
import { departmentNames, splitProductions, useProduction, useProductions } from '../api/productions'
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

export function LendForm({ organization: { id: organizationId, role, timeZone }, item, onClose }: Props) {
  const [to, setTo] = useState({ count: 1, productionId: '', personId: '', dueOn: '' })
  const [note, setNote] = useState('')
  const picksAnyone = canViewContacts(role)
  const productions = useProductions(organizationId)
  const { save, conflicts, edit } = useClaim(organizationId, onClose, (id, acceptedConflicts) =>
    api.POST('/api/orgs/{organizationId}/inventory/{itemId}/loans', {
      params: { path: { organizationId, itemId: item.id } },
      body: {
        id,
        count: to.count,
        productionId: to.productionId || null,
        contactId: (picksAnyone && to.personId) || null,
        teamEntryId: (!picksAnyone && to.personId) || null,
        dueOn: to.dueOn || null,
        note,
        acceptedConflicts,
      },
    }),
  )
  const change = (changes: Partial<typeof to>) => edit(() => setTo((now) => ({ ...now, ...changes })))
  const People = picksAnyone ? AnyPerson : TeamPerson

  return (
    <SavingForm title={`Lend ${item.name}`} save={save} action={conflicts.length > 0 ? 'Lend anyway' : 'Lend'}>
      {item.condition !== 'Good' && <p className="font-semibold">Condition: {conditionNames[item.condition]}</p>}
      <CountField label="How many" value={to.count} max={item.count - item.out} onChange={(count) => change({ count })} />
      <ProductionSelect
        label={picksAnyone ? 'For which production (optional)' : 'For which production'}
        none={picksAnyone ? 'No production' : 'Choose one'}
        value={to.productionId}
        // Someone from the other team may not be in this one.
        onChange={(productionId) => change(picksAnyone ? { productionId } : { productionId, personId: '' })}
        productions={productions.data && splitProductions(productions.data).current}
        required={!picksAnyone}
      />
      <People organizationId={organizationId} {...to} onChange={(personId) => change({ personId })} />
      <label className="font-semibold">
        Due back (optional)
        <input
          type="date"
          value={to.dueOn}
          min={wallNow(timeZone).slice(0, 10)}
          max="9999-12-31"
          onChange={(event) => change({ dueOn: event.target.value })}
          className="field mt-1 w-full font-normal"
        />
      </label>
      <div>
        <label className="font-semibold">
          Note (optional)
          <textarea
            value={note}
            readOnly={save.isPending}
            onChange={(event) => setNote(event.target.value)}
            maxLength={500}
            rows={2}
            className="field mt-1 w-full py-2 font-normal"
          />
        </label>
        <p className="text-ink-soft">Only people who can lend items see this and who has it.</p>
      </div>
      <ClaimConflicts conflicts={conflicts} />
    </SavingForm>
  )
}

interface PersonProps {
  organizationId: string
  productionId: string
  personId: string
  onChange: (personId: string) => void
}

/** Crew know only the names in a team, so they choose a place in it. */
function TeamPerson({ organizationId, productionId, ...select }: PersonProps) {
  // Without a production nothing is asked for, because the query would fail.
  return productionId ? <TeamSelect {...{ organizationId, productionId }} {...select} /> : null
}

function TeamSelect({ organizationId, productionId, personId, onChange }: PersonProps) {
  const { data } = useProduction(organizationId, productionId)
  // With the department, because two people can have the same name.
  const people = (data?.team ?? []).map(({ id, name, department }): [string, string] => [id, `${name}, ${departmentNames[department]}`])
  return <PersonSelect label="Who takes it (optional)" value={personId} onChange={onChange} people={people} isLoading={!data} />
}

function AnyPerson({ organizationId, productionId, personId, onChange }: PersonProps) {
  const { data } = useContacts(organizationId)
  return (
    <PersonSelect
      label={productionId ? 'Who takes it (optional)' : 'Who takes it'}
      value={personId}
      onChange={onChange}
      people={(data ?? []).map(({ id, name }) => [id, name])}
      isLoading={!data}
      required={!productionId}
    />
  )
}

interface SelectProps {
  label: string
  value: string
  onChange: (personId: string) => void
  people: [string, string][]
  isLoading: boolean
  required?: boolean
}

function PersonSelect({ label, value, onChange, people, isLoading, required }: SelectProps) {
  return (
    <label className="font-semibold">
      {label}
      <select value={value} onChange={(event) => onChange(event.target.value)} required={required} className="field mt-1 w-full font-normal">
        <option value="">{isLoading ? 'Loading names…' : required ? 'Choose someone' : 'Nobody in particular'}</option>
        {people.map(([id, name]) => (
          <option key={id} value={id}>
            {name}
          </option>
        ))}
      </select>
    </label>
  )
}
