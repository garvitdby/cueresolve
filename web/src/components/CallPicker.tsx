import { departmentNames, departments, useProduction } from '../api/productions'
import type { ScheduledEvent } from '../api/schedule'
import { LoadError } from './LoadError'

interface Props {
  organizationId: string
  productionId: string
  /** People already on the event. Some may have left the team since. */
  called: ScheduledEvent['called']
  selected: string[]
  onChange: (contactIds: string[]) => void
}

interface Person {
  contactId: string
  name: string
}

/** Calls whole departments or single people. Someone in two departments is one person, ticked in both. */
export function CallPicker({ organizationId, productionId, called, selected, onChange }: Props) {
  const { data, isError, refetch } = useProduction(organizationId, productionId)
  const team = (data?.team ?? []).flatMap(({ contactId, name, department }) =>
    contactId ? { contactId, name, department } : [],
  )
  const groups: { name: string; people: Person[] }[] = departments.map((department) => ({
    name: departmentNames[department],
    people: team.filter((entry) => entry.department === department),
  }))
  if (data) {
    groups.push({
      name: 'No longer in the team',
      people: called.flatMap(({ contactId, name }) =>
        contactId && !team.some((entry) => entry.contactId === contactId) ? { contactId, name } : [],
      ),
    })
  }

  const set = (people: Person[], isCalled: boolean) => {
    const ids = people.map(({ contactId }) => contactId)
    const others = selected.filter((id) => !ids.includes(id))
    onChange(isCalled ? [...others, ...ids] : others)
  }

  return (
    <fieldset className="min-w-0">
      <legend className="font-semibold">Who is called</legend>
      <p role="status" className="text-ink-soft">
        {selected.length === 0 ? 'Nobody called yet' : selected.length === 1 ? '1 person' : `${selected.length} people`}
      </p>
      {isError && <LoadError message="The team did not load." onRetry={refetch} />}
      {data === undefined && !isError && <p>Loading the team…</p>}
      {data && team.length === 0 && <p>This production has no team yet. Add people on its page, then call them here.</p>}
      <div className="mt-1 divide-y divide-line border-y border-line empty:hidden">
        {groups
          .filter(({ people }) => people.length > 0)
          .map(({ name, people }) => {
            const count = people.filter(({ contactId }) => selected.includes(contactId)).length
            return (
              <div key={name} className="py-1">
                <label className="flex min-h-11 items-center gap-3 font-semibold">
                  <input
                    type="checkbox"
                    checked={count === people.length}
                    ref={(box) => {
                      if (box) box.indeterminate = count > 0 && count < people.length
                    }}
                    onChange={(change) => set(people, change.target.checked)}
                    className="size-5 shrink-0 accent-cue"
                  />
                  <span className="min-w-0 break-words">
                    {name}{' '}
                    <span className="font-normal text-ink-soft">
                      ({count} of {people.length})
                    </span>
                  </span>
                </label>
                <details className="pl-8">
                  <summary className="flex min-h-11 cursor-pointer items-center text-cue underline underline-offset-4">
                    Choose people<span className="sr-only"> in {name}</span>
                  </summary>
                  {people.map((person) => (
                    <label key={person.contactId} className="flex min-h-11 items-center gap-3">
                      <input
                        type="checkbox"
                        checked={selected.includes(person.contactId)}
                        onChange={(change) => set([person], change.target.checked)}
                        className="size-5 shrink-0 accent-cue"
                      />
                      <span className="min-w-0 break-words">{person.name}</span>
                    </label>
                  ))}
                </details>
              </div>
            )
          })}
      </div>
    </fieldset>
  )
}
