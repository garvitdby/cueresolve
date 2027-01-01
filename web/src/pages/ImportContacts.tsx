import { useOutletContext } from 'react-router'
import { api } from '../api/client'
import { formatPhone } from '../api/contacts'
import { canManageContacts } from '../api/organizations'
import { CsvImport } from '../components/CsvImport'
import type { CurrentOrganization } from './Organization'

export function ImportContacts() {
  const { id: organizationId, role } = useOutletContext<CurrentOrganization>()
  const params = { path: { organizationId } }
  return (
    <CsvImport
      organizationId={organizationId}
      title="Import contacts from a spreadsheet"
      back="Back to contacts"
      refusal={!canManageContacts(role) && 'Only admins and production managers can import contacts.'}
      count={(number) => `${number} ${number === 1 ? 'contact' : 'contacts'}`}
      headings="Name,Phone,Email,Tags,Notes"
      fileName="cueresolve-contacts.csv"
      preview={async (csv) => {
        const { data, error } = await api.POST('/api/orgs/{organizationId}/contacts/import/preview', { params, body: { csv } })
        const rows = data?.rows.map(({ phone, email, tags, ...row }) => ({
          ...row,
          details: [phone && formatPhone(phone), email, tags.join(', ')].filter(Boolean).join(' · '),
        }))
        return { data: data && rows && { ...data, rows }, error }
      }}
      save={(csv) => api.POST('/api/orgs/{organizationId}/contacts/import', { params, body: { csv } })}
    >
      Save your sheet as CSV. The first row must hold headings, and only <b>Name</b> is required. Phone, Email, Tags and Notes are
      read too.
    </CsvImport>
  )
}
