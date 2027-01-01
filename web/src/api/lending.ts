import { useQuery } from '@tanstack/react-query'
import { api } from './client'
import { conditionNames, inventoryKey } from './inventory'
import type { Role } from './organizations'
import { formatDate } from './productions'
import type { components } from './schema'

export type Loan = components['schemas']['LoanResponse']
export type PastLoan = components['schemas']['PastLoanResponse']
export type Reservation = components['schemas']['ReservationResponse']
export type Claim = components['schemas']['ClaimResponse']

export const canLendItems = (role: Role) => role === 'Admin' || role === 'ProductionManager' || role === 'StageManager' || role === 'Crew'

export function useItemLending(organizationId: string, itemId: string) {
  return useQuery({
    queryKey: [...inventoryKey(organizationId), itemId, 'lending'],
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/inventory/{itemId}/lending', { params: { path: { organizationId, itemId } } })
      if (!data) throw new Error('Could not load who has the item')
      return data
    },
  })
}

/** Everything that is out, what is due first on top. */
export function useItemsOut(organizationId: string) {
  return useQuery({
    queryKey: [...inventoryKey(organizationId), 'out'],
    queryFn: async () => {
      const { data } = await api.GET('/api/orgs/{organizationId}/inventory/loans', { params: { path: { organizationId } } })
      if (!data) throw new Error('Could not load what is out')
      return data
    },
  })
}

/** Such as "Ravi, for Hamlet". Empty for members who may not know, and when both were deleted. */
export const describeBorrower = ({ person, production }: Pick<Loan, 'person' | 'production'>) =>
  person && production ? `${person}, for ${production}` : (person ?? production ?? '')

export function describeReturn({ dueOn, isOverdue }: Pick<Loan, 'dueOn' | 'isOverdue'>) {
  if (!dueOn) return 'No return date'
  return isOverdue ? `Overdue, was due ${formatDate(dueOn)}` : `Due back ${formatDate(dueOn)}`
}

export const formatDays = (from: string, to: string) => (from === to ? formatDate(from) : `${formatDate(from)} to ${formatDate(to)}`)

/** Such as "8 for Hamlet, 3 Jan 2027 to 9 Jan 2027". */
export const describeReservation = ({ count, production, fromDay, toDay }: Reservation) => `${count} for ${production}, ${formatDays(fromDay, toDay)}`

export function describePast({ lentOn, closedOn, isLost, condition }: PastLoan) {
  const end = isLost ? 'lost or broken' : 'came back'
  const state = !isLost && condition && condition !== 'Good' ? ` (${conditionNames[condition].toLowerCase()})` : ''
  return `Out ${formatDate(lentOn)}, ${end} ${formatDate(closedOn)}${state}`
}

/** Such as "8 reserved for Hamlet, 3 Jan 2027 to 9 Jan 2027". */
export function describeClaim(claim: Claim) {
  if (claim.isLoan) {
    const borrower = describeBorrower(claim)
    return `${claim.count} out${borrower && ` with ${borrower}`}, ${claim.to ? `until ${formatDate(claim.to)}` : 'without a return date'}`
  }
  return `${claim.count} reserved for ${claim.production}, ${formatDays(claim.from, claim.to ?? claim.from)}`
}
