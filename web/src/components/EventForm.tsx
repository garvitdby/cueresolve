import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router'
import type { Weekday } from '../api/availability'
import { sceneName, useCasting } from '../api/casting'
import { api } from '../api/client'
import { useOrganizations } from '../api/organizations'
import { canManageProductions, splitProductions, useProduction, useProductions } from '../api/productions'
import { lastRepeatDay, maxRepeatEvents, repeatDays, weekdayOf } from '../api/repeat'
import { callsFor, changedTimes, chosenBefore, followScenes, inScriptOrder, type Call, type ChosenScene, type Offset } from '../api/sceneCalls'
import {
  ConflictError,
  endsNextDay,
  eventFailure,
  eventTypeNames,
  eventTypes,
  toTimes,
  useVenues,
  type EventType,
  type ScheduledEvent,
} from '../api/schedule'
import { Button } from './Button'
import { CallPicker } from './CallPicker'
import { CallTimes } from './CallTimes'
import { Choice } from './Choice'
import { ConflictOverride } from './ConflictOverride'
import { Dialog } from './Dialog'
import { LoadError } from './LoadError'
import { RepeatPreview, type RepeatChoices } from './RepeatPreview'
import { ScenePicker } from './ScenePicker'
import { WeekdayPicker } from './WeekdayPicker'

interface Props {
  organizationId: string
  /** Left out when scheduling a new one. */
  event?: ScheduledEvent
  /** Chosen at first for a new one. */
  productionId?: string
  day?: string
  onClose: () => void
}

export function EventForm({ organizationId, event, productionId: firstProduction, day: firstDay, onClose }: Props) {
  const productions = useProductions(organizationId)
  const venues = useVenues(organizationId)
  const [productionId, setProductionId] = useState(event?.productionId ?? firstProduction ?? '')
  const [type, setType] = useState<EventType>(event?.type ?? 'Rehearsal')
  const [title, setTitle] = useState(event?.title ?? '')
  const [day, setDay] = useState(event?.startsAt.slice(0, 10) ?? firstDay ?? '')
  const [start, setStart] = useState(event?.startsAt.slice(11, 16) ?? '18:00')
  const [end, setEnd] = useState(event?.endsAt.slice(11, 16) ?? '21:00')
  const [venueId, setVenueId] = useState(event?.venueId ?? '')
  const [note, setNote] = useState(event?.note ?? '')
  // As they were when this form opened, so that only what is changed here is sent.
  const [saved] = useState(() => ({
    calls: (event?.called ?? []).flatMap(({ contactId, callOffset }): Call[] => (contactId ? [{ contactId, offset: callOffset }] : [])),
    scenes: (event?.scenes ?? []).map(
      (scene): ChosenScene => ({ id: scene.id, lineId: scene.lineId, name: sceneName(scene), offset: scene.startOffset }),
    ),
  }))
  const isSameProduction = event !== undefined && productionId === event.productionId
  const [calls, setCalls] = useState(saved.calls)
  const [scenes, setScenes] = useState(saved.scenes)
  const [chosenUnderstudies, setUnderstudies] = useState<boolean>()
  /** People called, taken off or given a time here. Changing the scenes leaves them alone. */
  const [byHand, setByHand] = useState<ReadonlySet<string>>(new Set())
  const [timedByHand, setTimedByHand] = useState<ReadonlySet<string>>(new Set())
  const calledIds = calls.map(({ contactId }) => contactId)
  const callsChanged = [...calledIds].sort().join() !== saved.calls.map(({ contactId }) => contactId).sort().join()
  const scenesChanged = scenes !== saved.scenes
  const casting = useCasting(organizationId, productionId)
  const team = useProduction(organizationId, productionId).data?.team ?? []
  const [reason, setReason] = useState(event?.overrideReason ?? '')
  const [isRepeating, setIsRepeating] = useState(false)
  const [chosenWeekdays, setWeekdays] = useState<Weekday[]>()
  const [lastDay, setLastDay] = useState('')
  const [isChecking, setIsChecking] = useState(false)
  const [choices, setChoices] = useState<RepeatChoices>({ skipped: [], reason: '' })
  const [repeatId] = useState(() => crypto.randomUUID())
  // Follows the date until someone chooses.
  const weekdays = chosenWeekdays ?? [weekdayOf(day) ?? []].flat()
  const days = isRepeating ? repeatDays(day, lastDay, weekdays) : []
  const queryClient = useQueryClient()

  const neededBy = (chosen: ChosenScene[], withUnderstudies: boolean) =>
    casting.data ? callsFor(chosen, casting.data, withUnderstudies) : { calls: [], uncast: [] }
  // Until someone chooses, they are in when one was called for the scenes of the saved event.
  const savedMain = neededBy(saved.scenes, false)
  const savedUnderstudies = neededBy(saved.scenes, true).calls.some(
    ({ contactId }) =>
      saved.calls.some((call) => call.contactId === contactId) && !savedMain.calls.some((call) => call.contactId === contactId),
  )
  const withUnderstudies = chosenUnderstudies ?? (isSameProduction && savedUnderstudies)
  const before = isSameProduction
    ? chosenBefore(saved.calls, neededBy(saved.scenes, savedUnderstudies).calls)
    : { people: [], times: [] }
  const needed = neededBy(scenes, withUnderstudies)
  const missing = needed.calls.filter(({ contactId }) => !calledIds.includes(contactId))
  const castIds = team.flatMap(({ contactId, department }) => (contactId && department === 'Cast' ? [contactId] : []))
  const unneeded = calledIds.filter((id) => castIds.includes(id) && !needed.calls.some(({ contactId }) => contactId === id))
  const nameOf = (id: string) =>
    [...team, ...(event?.called ?? [])].find(({ contactId }) => contactId === id)?.name ??
    needed.calls.find(({ contactId }) => contactId === id)?.name ??
    'Someone'

  const changeScenes = (chosen: ChosenScene[], understudies: boolean) => {
    setCalls(
      followScenes(
        calls,
        needed.calls,
        neededBy(chosen, understudies).calls,
        new Set([...byHand, ...before.people]),
        new Set([...timedByHand, ...before.times]),
      ),
    )
    setScenes(chosen)
    setUnderstudies(understudies)
  }
  const changePeople = (ids: string[]) => {
    const changed = [...ids.filter((id) => !calledIds.includes(id)), ...calledIds.filter((id) => !ids.includes(id))]
    setByHand(new Set([...byHand, ...changed]))
    setCalls(
      ids.map(
        (id) =>
          calls.find(({ contactId }) => contactId === id) ?? {
            contactId: id,
            offset: needed.calls.find(({ contactId }) => contactId === id)?.offset ?? null,
          },
      ),
    )
  }
  const changeTime = (id: string, offset: Offset) => {
    setByHand(new Set([...byHand, id]))
    setTimedByHand(new Set([...timedByHand, id]))
    setCalls(calls.map((call) => (call.contactId === id ? { ...call, offset } : call)))
  }

  // Conflicts found for other people or another time say nothing about these.
  const checked = JSON.stringify([productionId, day, start, end, calls])

  const save = useMutation({
    mutationFn: async ({ overrideReason }: { checked: string; overrideReason: string | null }) => {
      const body = {
        productionId,
        type,
        title,
        ...toTimes(day, start, end),
        venueId: venueId || null,
        note,
        // Leaving out an unchanged list keeps someone else's changes to it since this form opened.
        contactIds: isSameProduction && !callsChanged ? null : calledIds,
        callTimes: changedTimes(isSameProduction ? saved.calls : [], calls),
        scenes:
          isSameProduction && !scenesChanged
            ? null
            : inScriptOrder(scenes, casting.data?.scenes ?? []).map(({ id, lineId, offset }) => ({ id, lineId, startOffset: offset })),
        overrideReason,
      }
      const { response, error } = event
        ? await api.PUT('/api/orgs/{organizationId}/events/{eventId}', {
            params: { path: { organizationId, eventId: event.id } },
            body,
          })
        : await api.POST('/api/orgs/{organizationId}/events', { params: { path: { organizationId } }, body })
      if (!response.ok) throw eventFailure(error, 'The event was not saved. Please try again.')
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['organizations', organizationId] })
      onClose()
    },
  })

  const conflicts =
    save.error instanceof ConflictError && save.variables?.checked === checked ? save.error.conflicts : undefined

  const role = useOrganizations().data?.find(({ id }) => id === organizationId)?.role
  const canCreate = role !== undefined && canManageProductions(role)
  const all = productions.data ?? []
  const current = splitProductions(all).current
  // A finished one stays in the list when it is already chosen.
  const chosen = all.filter(({ id }) => id === productionId && !current.some((other) => other.id === id))

  if (isChecking) {
    return (
      <RepeatPreview
        organizationId={organizationId}
        events={{ id: repeatId, productionId, type, title, venueId: venueId || null, note, contactIds: calledIds }}
        times={days.map((each) => toTimes(each, start, end))}
        choices={choices}
        onChoices={setChoices}
        onBack={() => setIsChecking(false)}
        onClose={onClose}
      />
    )
  }

  return (
    <Dialog title={event ? 'Edit event' : 'Schedule event'} onClose={onClose}>
      {productions.isError && <LoadError message="The productions did not load." onRetry={productions.refetch} />}
      {venues.isError && <LoadError message="The venues did not load." onRetry={venues.refetch} />}
      <form
        className="mt-4 grid gap-4"
        onSubmit={(submitted) => {
          submitted.preventDefault()
          if (isRepeating) setIsChecking(true)
          else save.mutate({ checked, overrideReason: conflicts ? reason : null })
        }}
      >
        <label className="font-semibold">
          Production
          <select
            value={productionId}
            onChange={(change) => {
              setProductionId(change.target.value)
              // Another production has another team and script.
              const isBack = change.target.value === event?.productionId
              setCalls(isBack ? saved.calls : [])
              setScenes(isBack ? saved.scenes : [])
              setUnderstudies(undefined)
              setByHand(new Set())
              setTimedByHand(new Set())
            }}
            required
            className="field mt-1 w-full font-normal"
          >
            <option value="">{productions.data ? 'Choose a production' : 'Loading…'}</option>
            {[...chosen, ...current].map(({ id, title }) => (
              <option key={id} value={id}>
                {title}
              </option>
            ))}
          </select>
        </label>
        {productions.data && current.length === 0 && chosen.length === 0 && (
          <p>
            Every event belongs to a production, and none is in progress.{' '}
            {canCreate ? (
              <>
                <Link to={`/orgs/${organizationId}/productions`} className="text-cue underline underline-offset-4">
                  Go to Productions
                </Link>{' '}
                to create one, or to change the status of a finished one.
              </>
            ) : (
              'Ask an admin or production manager to create one.'
            )}
          </p>
        )}
        <label className="font-semibold">
          Type
          <select
            value={type}
            onChange={(change) => setType(change.target.value as EventType)}
            className="field mt-1 w-full font-normal"
          >
            {eventTypes.map((option) => (
              <option key={option} value={option}>
                {eventTypeNames[option]}
              </option>
            ))}
          </select>
        </label>
        <label className="font-semibold">
          Title (optional)
          <input
            value={title}
            onChange={(change) => setTitle(change.target.value)}
            maxLength={200}
            placeholder="Act 1 blocking"
            autoComplete="off"
            className="field mt-1 w-full font-normal"
          />
        </label>
        <label className="min-w-0 font-semibold">
          {isRepeating ? 'First date' : 'Date'}
          <input
            type="date"
            value={day}
            onChange={(change) => setDay(change.target.value)}
            required
            min="2000-01-01"
            max="2099-12-31"
            className="field mt-1 w-full font-normal"
          />
        </label>
        {!event && <Choice type="checkbox" label="Repeat every week" checked={isRepeating} onChange={setIsRepeating} />}
        {isRepeating && (
          <>
            <WeekdayPicker days={weekdays} onChange={setWeekdays} />
            <div>
              <label className="font-semibold">
                Last date
                <input
                  type="date"
                  value={lastDay}
                  onChange={(change) => setLastDay(change.target.value)}
                  required
                  min={day}
                  max={lastRepeatDay(day)}
                  className="field mt-1 w-full font-normal"
                />
              </label>
              <p role="status" className="mt-1 text-ink-soft">
                {!lastDay
                  ? 'Up to 26 weeks after the first date.'
                  : days.length === 0
                    ? 'No dates. Choose other weekdays or a later last date.'
                    : days.length > maxRepeatEvents
                      ? `${days.length} dates. Choose ${maxRepeatEvents} or fewer.`
                      : days.length === 1
                        ? '1 date'
                        : `${days.length} dates`}
              </p>
            </div>
          </>
        )}
        <div>
          <div className="grid grid-cols-2 gap-4">
            <label className="min-w-0 font-semibold">
              Starts
              <input
                type="time"
                value={start}
                onChange={(change) => setStart(change.target.value)}
                required
                className="field mt-1 w-full font-normal"
              />
            </label>
            <label className="min-w-0 font-semibold">
              Ends
              <input
                type="time"
                value={end}
                onChange={(change) => setEnd(change.target.value)}
                required
                className="field mt-1 w-full font-normal"
              />
            </label>
          </div>
          <p role="status" className="mt-1 text-ink-soft empty:hidden">
            {endsNextDay(start, end) && 'Ends the next day.'}
          </p>
        </div>
        <div>
          <label className="font-semibold">
            Venue
            <select
              value={venueId}
              onChange={(change) => setVenueId(change.target.value)}
              className="field mt-1 w-full font-normal"
            >
              <option value="">Not decided yet</option>
              {venues.data?.map(({ id, name }) => (
                <option key={id} value={id}>
                  {name}
                </option>
              ))}
            </select>
          </label>
          {venues.data?.length === 0 && (
            <p className="mt-1">
              <Link to={`/orgs/${organizationId}/calendar/venues`} className="text-cue underline underline-offset-4">
                Add your venues
              </Link>{' '}
              to stop double-bookings.
            </p>
          )}
        </div>
        {casting.isError && <LoadError message="The scenes did not load." onRetry={casting.refetch} />}
        {casting.data && !isRepeating && (scenes.length > 0 || casting.data.scenes.some(({ id }) => id !== null)) && (
          <div className="grid gap-2">
            <ScenePicker
              casting={casting.data}
              start={start}
              end={end}
              scenes={scenes}
              onScenes={(chosen) => changeScenes(chosen, withUnderstudies)}
              withUnderstudies={withUnderstudies}
              onUnderstudies={(understudies) => changeScenes(scenes, understudies)}
            />
            <div role="status" className="grid gap-2 break-words">
              {needed.uncast.length > 0 && <p className="font-semibold text-danger">Nobody plays {needed.uncast.join(', ')} yet.</p>}
              {scenes.length > 0 && missing.length > 0 && (
                <p>
                  In these scenes but not called: {missing.map(({ name }) => name).join(', ')}.{' '}
                  <button
                    type="button"
                    onClick={() => changePeople([...calledIds, ...missing.map(({ contactId }) => contactId)])}
                    className="min-h-11 font-semibold text-cue underline underline-offset-4"
                  >
                    Call them
                  </button>
                </p>
              )}
              {scenes.length > 0 && unneeded.length > 0 && (
                <p>Called, but not in these scenes: {unneeded.map(nameOf).join(', ')}.</p>
              )}
            </div>
          </div>
        )}
        {isRepeating && casting.data?.scenes.some(({ id }) => id !== null) && (
          <p className="text-ink-soft">You can choose scenes for each date after saving.</p>
        )}
        {productionId && (
          <CallPicker
            key={productionId}
            organizationId={organizationId}
            productionId={productionId}
            called={isSameProduction ? event.called : []}
            selected={calledIds}
            onChange={changePeople}
          />
        )}
        {!isRepeating && calls.length > 0 && (
          <CallTimes start={start} end={end} calls={calls} needed={needed.calls} nameOf={nameOf} onTime={changeTime} />
        )}
        <div>
          <label className="font-semibold">
            Note (optional)
            <textarea
              value={note}
              onChange={(change) => setNote(change.target.value)}
              maxLength={2000}
              rows={3}
              className="field mt-1 w-full py-2 font-normal"
            />
          </label>
          <p className="text-ink-soft">Everyone in your organization can read this, and anyone you send the call sheet to.</p>
        </div>
        {!isRepeating && conflicts && <ConflictOverride conflicts={conflicts} reason={reason} onReason={setReason} />}
        {!isRepeating && save.isError && !(save.error instanceof ConflictError) && (
          <p role="alert" className="font-semibold break-words text-danger">
            {save.error.message}
          </p>
        )}
        <div className="flex flex-wrap justify-end gap-3">
          <Button look="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button
            type="submit"
            disabled={save.isPending || (isRepeating && (days.length === 0 || days.length > maxRepeatEvents) && lastDay !== '')}
          >
            {isRepeating ? 'Check dates' : conflicts ? 'Save anyway' : 'Save'}
          </Button>
        </div>
      </form>
    </Dialog>
  )
}
