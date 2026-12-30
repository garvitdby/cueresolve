import { weekdays, type Weekday } from '../api/availability'
import { Choice } from './Choice'

export function WeekdayPicker({ days, onChange }: { days: Weekday[]; onChange: (days: Weekday[]) => void }) {
  return (
    <fieldset>
      <legend className="font-semibold">On</legend>
      <div className="grid grid-cols-2 gap-x-4">
        {weekdays.map((day) => (
          <Choice
            key={day}
            type="checkbox"
            label={day}
            checked={days.includes(day)}
            onChange={(isOn) => onChange(isOn ? [...days, day] : days.filter((other) => other !== day))}
          />
        ))}
      </div>
    </fieldset>
  )
}
