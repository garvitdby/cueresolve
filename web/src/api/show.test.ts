import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import type { Cue } from './cues'
import { findFiles } from './offline'
import { cuesByLine, followPlace, nextCueLine, recallPlace, rememberPlace } from './show'
import type { ScriptLine } from './scripts'

const lines = ['a', 'b', 'c', 'd'].map((id, position): ScriptLine => ({ id, position, kind: 'Direction', text: 'The castle', speaker: null }))
const cue = (lineId: string, number: number, details: Partial<Cue> = {}): Cue => ({
  id: `${lineId}${number}`,
  lineId,
  type: 'Light',
  number,
  place: 'Before',
  word: null,
  standbyNote: null,
  goNote: null,
  lostLine: null,
  ...details,
})

beforeEach(() => {
  const stored = new Map<string, string>()
  vi.stubGlobal('localStorage', { getItem: (key: string) => stored.get(key) ?? null, setItem: (key: string, value: string) => stored.set(key, value) })
})
afterEach(() => vi.unstubAllGlobals())

test('cues stand by their line in the order they are called, without those that need a place', () => {
  const byLine = cuesByLine({ lines, cues: [cue('b', 2, { place: 'After' }), cue('b', 9), cue('c', 3, { lostLine: 'Gone' }), cue('d', 4)] })
  expect([...byLine].map(([line, cues]) => [line, cues.map(({ number }) => number)])).toEqual([
    ['b', [9, 2]],
    ['d', [4]],
  ])
  expect([-1, 0, 1, 3].map((place) => nextCueLine(lines, byLine, place))).toEqual([1, 1, 3, -1])
})

test('a reload goes on where it was, but the next evening starts at the top', () => {
  expect(recallPlace('p', lines, 0)).toBe(0)
  rememberPlace('p', 'c', 2, 1000)
  expect(recallPlace('p', lines, 2000)).toBe(2)
  expect(recallPlace('other', lines, 2000)).toBe(0)
  expect(recallPlace('p', lines.slice(0, 1), 2000)).toBe(0)
  const others = lines.map((line) => ({ ...line, id: `new ${line.id}` }))
  expect(recallPlace('p', others, 2000)).toBe(2)
  expect(recallPlace('p', lines, 1000 + 7 * 3_600_000)).toBe(0)
})

test('the place is kept when a new version has other lines', () => {
  const script = (version: string, texts: string[]) => texts.map((text, index) => ({ id: `${version}${index}`, text }))
  const old = script('a', ['Scene 1', 'Yes.', 'Who is there?', 'Yes.', 'Come in.', 'Yes.', 'Sit down.'])
  const next = script('b', ['Scene 1', 'A storm.', 'Yes.', 'Who is there?', 'Yes.', 'Come in now.', 'Yes.', 'Sit down.'])
  expect(old.map((_, index) => followPlace(old, index, next))).toEqual([0, 2, 3, 4, 4, 6, 7])
  expect(followPlace(old, 5, old)).toBe(5)
  expect(followPlace(old, 5, script('c', ['Another', 'play']))).toBe(1)
})

test('a browser without storage still runs the show', () => {
  vi.stubGlobal('localStorage', null)
  rememberPlace('p', 'c', 2)
  expect(recallPlace('p', lines)).toBe(0)
})

test('the files a page needs are found', () => {
  const page = '<link rel="icon" href="/favicon.svg" /><script type="module" crossorigin src="/assets/a.js"></script><a href="https://x.example">'
  expect(findFiles(page, 'html')).toEqual(['/favicon.svg', '/assets/a.js'])
  expect(findFiles('a{src:url(/assets/b.woff2)format("woff2"),url("./c.woff2")}b{background:url(data:image/png;base64,x)}', 'css')).toEqual([
    '/assets/b.woff2',
    './c.woff2',
  ])
})
