import encodeQR from 'qr'
import { memo } from 'react'
import type { Item } from '../api/inventory'
import { labelSizes, labelUrl, toPath, toSheets, type LabelSize } from '../api/labels'

interface Props {
  organizationId: string
  items: Item[]
  size: LabelSize
  hasLines: boolean
}

/** A4 pages in their real size, so that they fit sticker sheets when printed without scaling. */
export function LabelSheets({ organizationId, items, size, hasLines }: Props) {
  const { width, height, columns, rows } = labelSizes[size]
  return toSheets(items, size).map((sheet, index) => (
    <div
      key={index}
      className="label-sheet"
      style={{ gridTemplateColumns: `repeat(${columns}, ${width}mm)`, gridTemplateRows: `repeat(${rows}, ${height}mm)` }}
    >
      {sheet.map(({ id, code, name }) => (
        <Label key={id} {...{ organizationId, code, name, size, hasLines }} />
      ))}
    </div>
  ))
}

interface LabelProps {
  organizationId: string
  code: string
  name: string
  size: LabelSize
  hasLines: boolean
}

const Label = memo(function Label({ organizationId, code, name, size, hasLines }: LabelProps) {
  const squares = encodeQR(labelUrl(window.location.origin, organizationId, code), 'raw', { ecc: 'medium', border: 2 })
  const isLarge = size === 'large'
  return (
    <div className={`flex items-center overflow-hidden ${hasLines ? 'outline outline-dashed outline-[0.2mm] outline-[#999]' : ''}`}>
      <svg
        viewBox={`0 0 ${squares.length} ${squares.length}`}
        shapeRendering="crispEdges"
        aria-hidden="true"
        className="shrink-0"
        style={{ width: isLarge ? '30mm' : '19mm', marginLeft: isLarge ? '1mm' : '0.5mm' }}
      >
        <path d={toPath(squares)} fill="#000" />
      </svg>
      <div className="min-w-0 flex-1 pr-[1.5mm] leading-tight text-black" style={{ fontSize: isLarge ? '10pt' : '6.5pt' }}>
        <p className="font-bold tabular-nums" style={{ fontSize: isLarge ? '16pt' : '10pt' }}>
          {code}
        </p>
        <p className={`break-words ${isLarge ? 'line-clamp-4' : 'line-clamp-3'}`}>{name}</p>
      </div>
    </div>
  )
})
