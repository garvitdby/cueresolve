import { expect, test } from 'vitest'
import { readScriptFile } from './readScriptFile'
import { applyEdit, onlySpeaker, speakersOf, splitSections, type ScriptLine, type ScriptLineKind } from './scripts'

const line = (id: string, position: number, kind: ScriptLineKind = 'Direction', speaker: string | null = null): ScriptLine => ({
  id,
  position,
  kind,
  text: `Text ${id}`,
  speaker,
})
const play = [
  line('title', 1),
  line('act', 2, 'Act'),
  line('one', 3, 'Scene'),
  line('a', 4, 'Speech', 'राम'),
  line('b', 5, 'Speech', 'Sita'),
  line('two', 6, 'Scene'),
  line('c', 7, 'Speech', 'Sita'),
]
const ids = (lines: ScriptLine[]) => lines.map(({ id }) => id)

test('an edit replaces, adds and removes lines in their place', () => {
  const edit = { lines: [{ ...play[3], text: 'New' }, line('new', 4.5)], removedId: 'b', isRenumbered: false }
  const lines = applyEdit(play, edit)
  expect(ids(lines)).toEqual(['title', 'act', 'one', 'a', 'new', 'two', 'c'])
  expect(lines[3].text).toBe('New')
  expect(ids(applyEdit(play, { lines: [], removedId: null, isRenumbered: false }))).toEqual(ids(play))
})

test('a script is split at its headings', () => {
  const sections = splitSections(play)
  expect(sections.map(({ title }) => title)).toEqual(['Before the first scene', 'Text act', 'Text one', 'Text two'])
  expect(sections.map(({ lines }) => ids(lines))).toEqual([['title'], ['act'], ['one', 'a', 'b'], ['two', 'c']])
  expect(splitSections([])).toEqual([])
})

test('one speaker’s lines keep their headings', () => {
  expect(speakersOf(play)).toEqual([
    { name: 'Sita', lines: 2 },
    { name: 'राम', lines: 1 },
  ])
  expect(onlySpeaker(splitSections(play), 'राम').map(({ lines }) => ids(lines))).toEqual([['one', 'a']])
})

test('script files are read as Unicode, and others are explained', async () => {
  expect(await readScriptFile(new Blob(['राम : चलो']))).toBe('राम : चलो')
  const units = Uint16Array.from([0xfeff, ...Array.from('राम', (letter) => letter.charCodeAt(0))])
  expect(await readScriptFile(new Blob([units]))).toBe('राम')
  await expect(readScriptFile(new Blob([new Uint8Array([0x50, 0x4b, 3, 4])]))).rejects.toThrow('Word files')
  await expect(readScriptFile(new Blob([new Uint8Array([0xd0, 0xcf, 0x11, 0xe0])]))).rejects.toThrow('Word files')
  await expect(readScriptFile(new Blob(['%PDF-1.7']))).rejects.toThrow('PDF files')
  await expect(readScriptFile(new Blob([new Uint8Array([0x4a, 0xe9, 0x20])]))).rejects.toThrow('UTF-8')
})
