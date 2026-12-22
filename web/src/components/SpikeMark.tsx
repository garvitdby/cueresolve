type Corner = 'top-left' | 'bottom-right'

/** An L of spike tape, as stage managers use to mark where something stands. */
export function SpikeMark({ corner }: { corner: Corner }) {
  const place =
    corner === 'top-left' ? 'left-0 top-0 border-l-8 border-t-8' : 'bottom-0 right-0 border-b-8 border-r-8'
  return <span aria-hidden className={`absolute size-9 border-tape-yellow ${place}`} />
}
