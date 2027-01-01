import type { Item } from './inventory'

/**
 * What the code on a label says. In capitals, and without a word more than needed, because then it has fewer and
 * larger squares, which a phone reads from further away. Addresses in the app work in capitals too.
 */
export const labelUrl = (origin: string, organizationId: string, code: string) =>
  `${origin}/i/${organizationId.replaceAll('-', '')}/${code}`.toUpperCase()

export type Label = { kind: 'code'; code: string } | { kind: 'otherGroup' } | { kind: 'unknown' }

/** Any address in front is fine, so that labels survive a move of the site. */
export function readLabel(text: string, organizationId: string): Label {
  const match = /\/I\/([0-9A-F]{32})\/([0-9A-Z]{4})$/.exec(text.trim().toUpperCase())
  if (!match) return { kind: 'unknown' }
  return match[1] === organizationId.replaceAll('-', '').toUpperCase() ? { kind: 'code', code: match[2] } : { kind: 'otherGroup' }
}

/** Undefined when it cannot be one. */
export function organizationIdOf(compact: string) {
  const match = /^([0-9a-f]{8})([0-9a-f]{4})([0-9a-f]{4})([0-9a-f]{4})([0-9a-f]{12})$/i.exec(compact)
  return match?.slice(1).join('-').toLowerCase()
}

export const findByCode = (items: Item[], code: string) => items.find((item) => item.code === code.trim().toUpperCase())

/** In millimetres on A4, as the common sticker sheets with 24 and 65 labels have them. */
export const labelSizes = {
  large: { name: 'Large, 24 on a sheet (64 × 34 mm)', width: 63.5, height: 33.9, columns: 3, rows: 8 },
  small: { name: 'Small, 65 on a sheet (38 × 21 mm)', width: 38.1, height: 21.2, columns: 5, rows: 13 },
}
export type LabelSize = keyof typeof labelSizes

export function toSheets<T>(labels: T[], size: LabelSize) {
  const perSheet = labelSizes[size].columns * labelSizes[size].rows
  return Array.from({ length: Math.ceil(labels.length / perSheet) }, (_, sheet) => labels.slice(sheet * perSheet, (sheet + 1) * perSheet))
}

/** The dark squares as one shape, each run in a row as one piece. */
export function toPath(squares: boolean[][]) {
  let path = ''
  squares.forEach((row, y) => {
    for (let x = 0; x < row.length; x++) {
      if (!row[x]) continue
      const start = x
      while (row[x + 1]) x++
      path += `M${start} ${y}h${x + 1 - start}v1H${start}z`
    }
  })
  return path
}
