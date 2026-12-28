import { expect, test } from 'vitest'
import { MAX_FILE_BYTES, readCsvFile } from './readCsvFile'

test('reads UTF-8, with or without a marker', async () => {
  expect(await readCsvFile(new Blob(['Name\nरवि']))).toBe('Name\nरवि')
  expect(await readCsvFile(new Blob(['\uFEFFName\nरवि']))).toBe('Name\nरवि')
})

test('reads UTF-16, which Excel calls Unicode text', async () => {
  const text = 'Name\nरवि'
  const units = Uint16Array.from([0xfeff, ...Array.from(text, (_, i) => text.charCodeAt(i))])
  expect(await readCsvFile(new Blob([units]))).toBe(text)
})

test('reads the old Windows character set', async () => {
  expect(await readCsvFile(new Blob([new Uint8Array([0x4a, 0x6f, 0x73, 0xe9])]))).toBe('José')
})

test('explains files it cannot use', async () => {
  await expect(readCsvFile(new Blob([new Uint8Array([0x50, 0x4b, 3, 4])]))).rejects.toThrow('Excel workbook')
  await expect(readCsvFile(new Blob([new Uint8Array(MAX_FILE_BYTES + 1)]))).rejects.toThrow('1 MB')
})
