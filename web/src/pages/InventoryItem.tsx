import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useNavigate, useOutletContext, useParams } from 'react-router'
import { api } from '../api/client'
import { canManageInventory, categoryNames, conditionNames, inventoryKey, placesOf, useItems } from '../api/inventory'
import { canLendItems } from '../api/lending'
import { failure } from '../api/organizations'
import { Button } from '../components/Button'
import { ConfirmDialog } from '../components/ConfirmDialog'
import { ItemForm } from '../components/ItemForm'
import { ItemLending } from '../components/ItemLending'
import { ItemPhoto } from '../components/ItemPhoto'
import { LoadError } from '../components/LoadError'
import type { CurrentOrganization } from './Organization'

export function InventoryItem() {
  const organization = useOutletContext<CurrentOrganization>()
  const { id, role } = organization
  const { itemId = '' } = useParams()
  const { data, isError, refetch } = useItems(id)
  const [open, setOpen] = useState<'edit' | 'delete'>()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const params = { path: { organizationId: id, itemId } }

  const retire = useMutation({
    mutationFn: async (isRetired: boolean) => {
      const { response, error } = await api.PUT('/api/orgs/{organizationId}/inventory/{itemId}/retirement', { params, body: { isRetired } })
      if (!response.ok) throw failure(error, 'This was not saved. Please try again.')
      await queryClient.invalidateQueries({ queryKey: inventoryKey(id) })
    },
  })
  const remove = useMutation({
    mutationFn: async () => {
      const { response, error } = await api.DELETE('/api/orgs/{organizationId}/inventory/{itemId}', { params })
      if (!response.ok) throw failure(error, 'The item was not deleted. Please try again.')
    },
    onSuccess: async () => {
      await navigate(`/orgs/${id}/inventory`, { replace: true })
      await queryClient.invalidateQueries({ queryKey: inventoryKey(id) })
    },
  })

  const back = (
    <Link to={`/orgs/${id}/inventory`} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
      Back to the inventory
    </Link>
  )
  if (isError && !data) return <LoadError message="The item did not load." onRetry={refetch} />
  if (!data) return <p role="status">Loading the item…</p>
  const item = data.find((one) => one.id === itemId)
  if (!item) {
    return (
      <>
        {back}
        <h2 className="mt-2 text-xl font-bold">This item no longer exists</h2>
      </>
    )
  }

  const canEdit = canManageInventory(role)
  return (
    <section aria-labelledby="item">
      {back}
      <h2 id="item" className="mt-2 text-2xl font-bold break-words">
        {item.name}
      </h2>
      {item.isRetired && <p className="mt-1 font-semibold">Retired: no longer used, kept for its history.</p>}
      <div className="mt-4 grid items-start gap-6 md:grid-cols-2">
        <dl className="grid grid-cols-[auto_1fr] gap-x-6 gap-y-2">
          {[
            ['Code', item.code],
            ['Category', categoryNames[item.category]],
            ['How many', String(item.count)],
            ['Condition', conditionNames[item.condition]],
            ['Size', item.size],
            ['Kept in', item.place],
            ['Note', item.note],
          ].map(([label, value]) => (
            <div key={label} className="col-span-2 grid grid-cols-subgrid">
              <dt className="text-ink-soft">{label}</dt>
              <dd className="min-w-0 break-words whitespace-pre-line">{value || 'Not recorded'}</dd>
            </div>
          ))}
        </dl>
        <ItemPhoto organizationId={id} item={item} canEdit={canEdit} />
      </div>
      {canLendItems(role) && !item.isRetired && (
        <Link
          to={`/orgs/${id}/inventory/labels?item=${item.id}`}
          className="mt-2 inline-flex min-h-11 items-center font-semibold text-cue underline underline-offset-4"
        >
          Print a label
        </Link>
      )}
      <ItemLending organization={organization} item={item} />
      {canEdit && (
        <div className="mt-6 flex flex-wrap gap-3 border-t border-line pt-4">
          <Button onClick={() => setOpen('edit')}>Edit item</Button>
          <Button look="secondary" onClick={() => retire.mutate(!item.isRetired)} disabled={retire.isPending}>
            {item.isRetired ? 'Bring back into use' : 'Retire'}
          </Button>
          <button type="button" onClick={() => setOpen('delete')} className="min-h-11 font-semibold text-danger underline underline-offset-4">
            Delete item
          </button>
        </div>
      )}
      {retire.isError && (
        <p role="alert" className="mt-3 font-semibold text-danger">
          {retire.error.message}
        </p>
      )}
      {open === 'edit' && <ItemForm organizationId={id} item={item} places={placesOf(data)} onClose={() => setOpen(undefined)} />}
      {open === 'delete' && (
        <ConfirmDialog
          title={`Delete ${item.name}?`}
          action="Delete"
          isDanger
          isPending={remove.isPending}
          error={remove.error?.message}
          onConfirm={() => remove.mutate()}
          onClose={() => setOpen(undefined)}
        >
          <p>The item, its photo and its reservations are deleted for good. If you only stopped using it, retire it instead.</p>
        </ConfirmDialog>
      )}
    </section>
  )
}
