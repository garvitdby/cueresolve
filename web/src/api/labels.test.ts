import encodeQR from 'qr'
import decodeQR from 'qr/decode.js'
import { expect, test } from 'vitest'
import { labelUrl, organizationIdOf, readLabel, toPath, toSheets } from './labels'

const organizationId = '019b7a3c-52f1-7c3e-9a41-0d2b6f1e8c77'
const text = labelUrl('https://cueresolve.garvitdubey.me', organizationId, 'B4KX')

test('a label leads back to its item', () => {
  expect(text).toBe('HTTPS://CUERESOLVE.GARVITDUBEY.ME/I/019B7A3C52F17C3E9A410D2B6F1E8C77/B4KX')
  expect(readLabel(text, organizationId)).toEqual({ kind: 'code', code: 'B4KX' })
  expect(readLabel(text.toLowerCase(), organizationId)).toEqual({ kind: 'code', code: 'B4KX' })
  expect(readLabel(text, organizationId.replace('0', '1'))).toEqual({ kind: 'otherGroup' })
  for (const other of ['https://example.com', 'B4KX', `${text}/more`, '']) expect(readLabel(other, organizationId)).toEqual({ kind: 'unknown' })
  expect(organizationIdOf(organizationId.replaceAll('-', '').toUpperCase())).toBe(organizationId)
  expect(organizationIdOf('019b')).toBeUndefined()
})

test('the code stays coarse enough for a small label, and can be read back', () => {
  const squares = encodeQR(text, 'raw', { ecc: 'medium', border: 2 })
  expect(squares.length).toBe(33 + 4)
  const scale = 4
  const side = squares.length * scale
  const data = new Uint8ClampedArray(side * side * 4).fill(255)
  for (let y = 0; y < side; y++)
    for (let x = 0; x < side; x++) if (squares[Math.floor(y / scale)][Math.floor(x / scale)]) data.fill(0, (y * side + x) * 4, (y * side + x) * 4 + 3)
  expect(decodeQR({ width: side, height: side, data })).toBe(text)
})

test('runs of squares are drawn as one piece', () => {
  expect(toPath([[true, true, false, true], [false, false, false, false]])).toBe('M0 0h2v1H0zM3 0h1v1H3z')
})

test('labels fill sheet after sheet', () => {
  const labels = Array.from({ length: 25 }, (_, index) => index)
  expect(toSheets(labels, 'large').map((sheet) => sheet.length)).toEqual([24, 1])
  expect(toSheets(labels, 'small')).toHaveLength(1)
  expect(toSheets([], 'small')).toEqual([])
})
