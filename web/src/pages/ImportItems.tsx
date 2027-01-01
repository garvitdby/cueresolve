import { useOutletContext } from 'react-router'
import { api } from '../api/client'
import { canManageInventory, categoryNames, conditionNames, describeItem } from '../api/inventory'
import { CsvImport } from '../components/CsvImport'
import type { CurrentOrganization } from './Organization'

export function ImportItems() {
  const { id: organizationId, role } = useOutletContext<CurrentOrganization>()
  const params = { path: { organizationId } }
  return (
    <CsvImport
      organizationId={organizationId}
      title="Import inventory from a spreadsheet"
      back="Back to the inventory"
      refusal={!canManageInventory(role) && 'Only admins, production managers and stage managers can import items.'}
      count={(number) => `${number} ${number === 1 ? 'item' : 'items'}`}
      headings="Name,Category,Count,Size,Condition,Place,Notes"
      fileName="cueresolve-inventory.csv"
      preview={async (csv) => {
        const { data, error } = await api.POST('/api/orgs/{organizationId}/inventory/import/preview', { params, body: { csv } })
        const rows = data?.rows.map(({ details, ...row }) => ({
          ...row,
          name: details.name,
          note: details.note,
          details: [categoryNames[details.category], conditionNames[details.condition], describeItem(details)].filter(Boolean).join(' · '),
        }))
        return { data: data && rows && { ...data, rows }, error }
      }}
      save={(csv) => api.POST('/api/orgs/{organizationId}/inventory/import', { params, body: { csv } })}
    >
      Save your sheet as CSV. The first row must hold headings, and only <b>Name</b> is required. Category, Count, Size, Condition,
      Place and Notes are read too. Categories are {Object.values(categoryNames).join(', ')}.{' '}
      <b>Everyone in your organization will be able to read all of it, notes included.</b>
    </CsvImport>
  )
}
