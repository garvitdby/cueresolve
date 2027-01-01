import { memo, useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { cueTypeNames, describePlace, type Cue } from '../api/cues'
import { splitSections, type ScriptLine } from '../api/scripts'
import { cuesByLine, nextCueLine, readSetting, rememberPlace, writeSetting, type Show } from '../api/show'
import { Dialog } from './Dialog'
import { ScriptText } from './ScriptText'
import { tapes } from './tapes'
import { useWakeLock } from './useWakeLock'

interface Props {
  productionId: string
  show: Show
  /** The line to begin at. */
  start: number
  onPlace: (index: number) => void
  isMenuOpen: boolean
  setIsMenuOpen: (isOpen: boolean) => void
  leave: string
  /** Short, always in sight. */
  status: string
  isReady: boolean
  /** About the saved copy, for the menu. */
  children: ReactNode
}

// Page keys are what presentation clickers send.
const steps: Record<string, number> = {
  ' ': 1,
  ArrowDown: 1,
  ArrowRight: 1,
  PageDown: 1,
  ArrowUp: -1,
  ArrowLeft: -1,
  PageUp: -1,
}

const sizes = [1.125, 1.375, 1.75, 2.25, 3]
const sizeKey = 'show-size'
const readSize = () => {
  const size = Number(readSetting(sizeKey) ?? 1)
  return sizes[size] ? size : 1
}

const button = 'min-h-12 rounded border border-ink-soft bg-sheet px-4 font-semibold'

export function ShowStage({ productionId, show, start, onPlace, isMenuOpen, setIsMenuOpen, leave, status, isReady, children }: Props) {
  const { title, lines } = show
  const byLine = useMemo(() => cuesByLine(show), [show])
  const sections = useMemo(() => {
    const places = new Map(lines.map(({ id }, place) => [id, place]))
    return splitSections(lines).map(({ id, title }) => ({ id, title, start: places.get(id)! }))
  }, [lines])
  const [index, setIndex] = useState(start)
  const [size, setSize] = useState(readSize)
  const script = useRef<HTMLDivElement>(null)
  const panel = useRef<HTMLDivElement>(null)
  useWakeLock()

  const goTo = (place: number) => setIndex(Math.max(0, Math.min(lines.length - 1, place)))
  const next = nextCueLine(lines, byLine, index)
  const goCues = byLine.get(lines[index].id) ?? []
  const standby = next < 0 ? [] : byLine.get(lines[next].id)!
  const lost = show.cues.filter(({ lostLine }) => lostLine).length
  const section = sections.findLast(({ start }) => start <= index)

  useEffect(() => {
    rememberPlace(productionId, lines[index].id, index)
    onPlace(index)
  })
  useLayoutEffect(() => {
    const box = script.current
    if (!box) return
    const centre = () => box.querySelector(`[data-index="${index}"]`)?.scrollIntoView({ block: 'center' })
    centre()
    // Turning a phone wraps all the lines above differently, and the line would end up far away.
    const observer = new ResizeObserver(centre)
    observer.observe(box)
    return () => observer.disconnect()
  }, [index, size])
  useLayoutEffect(() => {
    // The cue to call now is at its top.
    if (panel.current) panel.current.scrollTop = 0
  }, [index])

  useEffect(() => {
    if (isMenuOpen) return
    const onKey = (event: KeyboardEvent) => {
      const step = steps[event.key]
      if (!step || event.ctrlKey || event.altKey || event.metaKey) return
      // On a button the space bar presses that button.
      if (event.key === ' ' && event.target instanceof HTMLElement && event.target.closest('button, a')) return
      // Someone who tabbed to the cues scrolls through long notes with the arrows. Page keys always move, for clickers.
      if (event.key.startsWith('Arrow') && panel.current?.matches(':focus-visible')) return
      event.preventDefault()
      // Holding the space bar a moment too long must not run ahead.
      if (event.repeat && event.key === ' ') return
      setIndex((place) => Math.max(0, Math.min(lines.length - 1, place + step)))
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [isMenuOpen, lines.length])

  const changeSize = (change: number) => {
    const wanted = Math.max(0, Math.min(sizes.length - 1, size + change))
    setSize(wanted)
    writeSetting(sizeKey, String(wanted))
  }

  return (
    <div
      className="flex h-dvh flex-col"
      // After a click the next space bar belongs to the script again, not to the button that was clicked.
      onClick={(event) => {
        if (event.detail > 0 && !isMenuOpen && event.target instanceof HTMLElement && event.target.closest('button')) script.current?.focus({ preventScroll: true })
      }}
    >
      <header className="flex items-center gap-3 border-b border-line px-4 py-1">
        <h1 className="min-w-0 flex-1 truncate font-semibold">
          {title}
          {section && <span className="font-normal text-ink-soft"> · {section.title}</span>}
        </h1>
        <p className={`shrink-0 text-sm font-semibold ${isReady ? 'text-tape-green' : 'text-tape-yellow'}`}>{status}</p>
        <button type="button" onClick={() => setIsMenuOpen(true)} className="min-h-11 shrink-0 font-semibold underline underline-offset-4">
          Menu
        </button>
      </header>

      <div
        ref={script}
        role="region"
        aria-label="Script"
        tabIndex={-1}
        className="min-h-0 flex-1 overflow-y-auto px-4 outline-none"
        style={{ fontSize: `${sizes[size]}rem`, lineHeight: 1.4 }}
        onClick={(event) => {
          const row = event.target instanceof HTMLElement && event.target.closest<HTMLElement>('[data-index]')
          if (row) goTo(Number(row.dataset.index))
        }}
      >
        {/* Room to bring the first and last line to the middle. On the box that scrolls, it would push the buttons off the screen. */}
        <div className="mx-auto max-w-4xl py-[40vh]">
          {lines.map((line, place) => (
            <Row
              key={line.id}
              line={line}
              index={place}
              isCurrent={place === index}
              showsSpeaker={line.speaker !== lines[place - 1]?.speaker}
              cues={byLine.get(line.id)}
            />
          ))}
        </div>
      </div>

      <footer className="border-t border-line bg-floor px-4 pt-2 pb-[max(0.75rem,env(safe-area-inset-bottom))]">
        {lost > 0 && (
          <p className="text-sm font-semibold text-tape-yellow">
            {lost === 1 ? '1 cue has no place in the script and is not shown.' : `${lost} cues have no place in the script and are not shown.`}
          </p>
        )}
        <div ref={panel} role="region" aria-label="Cues" tabIndex={0} className="grid max-h-[35dvh] gap-x-6 gap-y-2 overflow-y-auto sm:grid-cols-2">
          <section aria-labelledby="go">
            <h2 id="go" className="font-bold">
              Go on this line
            </h2>
            <div aria-live="polite">
              {goCues.length === 0 && <p className="text-ink-soft">No cue</p>}
              {goCues.map((cue) => (
                <CueCall key={cue.id} cue={cue} note={cue.goNote} isGo />
              ))}
            </div>
          </section>
          <section aria-labelledby="standby">
            <h2 id="standby" className="font-bold">
              Standby{next >= 0 && <span className="font-normal text-ink-soft"> in {next - index === 1 ? '1 line' : `${next - index} lines`}</span>}
            </h2>
            {standby.length === 0 && <p className="text-ink-soft">No more cues</p>}
            {standby.map((cue) => (
              <CueCall key={cue.id} cue={cue} note={cue.standbyNote} />
            ))}
          </section>
        </div>
        <div className="mt-2 flex gap-2">
          <button type="button" onClick={() => goTo(index - 1)} className={button}>
            Back
          </button>
          <button type="button" onClick={() => next >= 0 && goTo(next)} className={button}>
            Next cue
          </button>
          <button type="button" onClick={() => goTo(index + 1)} className={`${button} flex-1 border-2 border-cue`}>
            Next line
          </button>
        </div>
      </footer>

      {isMenuOpen && (
        <Dialog title="Show mode" onClose={() => setIsMenuOpen(false)}>
          <div className="mt-4 grid gap-5">
            {children}
            {/* With a button, because Windows reports every arrow press in a closed menu as a choice. */}
            <form
              className="flex items-end gap-2"
              onSubmit={(event) => {
                event.preventDefault()
                goTo(Number(new FormData(event.currentTarget).get('start')))
                setIsMenuOpen(false)
              }}
            >
              <label className="min-w-0 flex-1 font-semibold">
                Scene
                <select name="start" defaultValue={section?.start} className="field mt-1 w-full font-normal">
                  {sections.map(({ id, title, start }) => (
                    <option key={id} value={start}>
                      {title.slice(0, 80)}
                    </option>
                  ))}
                </select>
              </label>
              <button type="submit" className={button}>
                Go
              </button>
            </form>
            <div role="group" aria-label="Text size" className="flex flex-wrap items-center gap-2">
              <button type="button" onClick={() => changeSize(-1)} className={button}>
                Smaller text
              </button>
              <button type="button" onClick={() => changeSize(1)} className={button}>
                Larger text
              </button>
            </div>
            {document.fullscreenEnabled && (
              <button
                type="button"
                onClick={() => {
                  void (document.fullscreenElement ? document.exitFullscreen() : document.documentElement.requestFullscreen()).catch(() => undefined)
                  setIsMenuOpen(false)
                }}
                className={button}
              >
                {document.fullscreenElement ? 'Leave full screen' : 'Full screen'}
              </button>
            )}
            <p className="text-sm text-ink-soft">
              Space, arrow and page keys move line by line, and so do presentation clickers. Tap a line to go to it.
            </p>
            <div className="flex flex-wrap items-center justify-between gap-3">
              <a href={leave} className="inline-flex min-h-11 items-center text-cue underline underline-offset-4">
                Leave show mode
              </a>
              <button type="button" onClick={() => setIsMenuOpen(false)} className={button}>
                Close
              </button>
            </div>
          </div>
        </Dialog>
      )}
    </div>
  )
}

const name = (cue: Cue) => `${cueTypeNames[cue.type]} ${cue.number}`

function CueCall({ cue, note, isGo }: { cue: Cue; note: string | null; isGo?: boolean }) {
  return (
    <p className={`mt-1 border-l-8 pl-3 break-words ${tapes[cue.type]}`}>
      <span className={isGo ? 'text-2xl font-bold' : 'text-lg font-bold'}>{name(cue)}</span>{' '}
      <span className="text-ink-soft">{describePlace(cue)}</span>
      {note && <span className="block whitespace-pre-line">{note}</span>}
    </p>
  )
}

interface RowProps {
  line: ScriptLine
  index: number
  isCurrent: boolean
  showsSpeaker: boolean
  cues?: Cue[]
}

/** Remembered, so that a step in a long script draws two lines again and not thousands. */
const Row = memo(function Row({ line, index, isCurrent, showsSpeaker, cues }: RowProps) {
  return (
    <div
      data-index={index}
      aria-current={isCurrent || undefined}
      className={`border-l-4 py-1 pl-3 ${isCurrent ? 'border-cue bg-sheet' : 'border-transparent'}`}
    >
      <ScriptText {...line} showsSpeaker={showsSpeaker} />
      {cues && <p className="text-[0.7em] font-semibold text-tape-yellow">{cues.map((cue) => `${name(cue)} ${describePlace(cue).toLowerCase()}`).join(', ')}</p>}
    </div>
  )
})
