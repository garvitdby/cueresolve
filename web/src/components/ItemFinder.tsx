import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import { findByCode, readLabel } from '../api/labels'
import type { Item } from '../api/inventory'
import { Button } from './Button'

// Loaded with the camera, because most visits do not scan.
const Scanner = lazy(() => import('./Scanner').then((file) => ({ default: file.Scanner })))

interface Props {
  organizationId: string
  items: Item[]
  /** Hidden while something else is being done, with the camera kept ready. */
  isHidden: boolean
  /** Why an item cannot be chosen here, or undefined. */
  refuse?: (item: Item) => string | undefined
  onFound: (item: Item) => void
}

/** How long a label has to be out of sight before it counts as scanned again. */
const forgetAfter = 2000

/** Finds an item by its label: with the camera, or by typing the code. */
export function ItemFinder({ organizationId, items, isHidden, refuse, onFound }: Props) {
  const [usesCamera, setUsesCamera] = useState(false)
  const [code, setCode] = useState('')
  const [problem, setProblem] = useState('')

  const choose = (typed: string) => {
    const item = findByCode(items, typed)
    const reason = item ? refuse?.(item) : `No item has the code ${typed.trim().toUpperCase()}.`
    setProblem(reason ?? '')
    if (!item || reason) return
    setCode('')
    navigator.vibrate?.(60)
    onFound(item)
  }
  const last = useRef({ text: '', at: 0 })
  useEffect(() => {
    // The label that was just dealt with is often still in front of the camera.
    if (!isHidden) last.current.at = Date.now()
  }, [isHidden])
  const read = (text: string) => {
    const isSame = text === last.current.text && Date.now() - last.current.at < forgetAfter
    last.current = { text, at: Date.now() }
    if (isSame) return
    const label = readLabel(text, organizationId)
    if (label.kind === 'code') return choose(label.code)
    setProblem(label.kind === 'otherGroup' ? 'This label belongs to another organization.' : 'This is not an inventory label.')
  }

  return (
    <div className={isHidden ? 'hidden' : 'grid gap-5'}>
      {usesCamera ? (
        <div>
          <Suspense fallback={<p role="status">Starting the camera…</p>}>
            <Scanner isPaused={isHidden} onText={read} />
          </Suspense>
        </div>
      ) : (
        <div>
          <Button onClick={() => setUsesCamera(true)}>Scan with the camera</Button>
        </div>
      )}
      <form
        className="flex max-w-sm items-end gap-3"
        onSubmit={(event) => {
          event.preventDefault()
          choose(code)
        }}
      >
        <label className="min-w-0 flex-1 font-semibold">
          Or type the code
          <input
            value={code}
            onChange={(event) => setCode(event.target.value)}
            required
            maxLength={8}
            autoComplete="off"
            autoCapitalize="characters"
            spellCheck={false}
            placeholder="B4KX"
            className="field mt-1 w-full font-normal uppercase"
          />
        </label>
        <Button type="submit" look="secondary">
          Find
        </Button>
      </form>
      <p role="status" className="font-semibold break-words text-danger">
        {problem}
      </p>
    </div>
  )
}
