/** The server's limits are a little higher. */
const MAX_IMAGE_BYTES = 110_000
const MAX_THUMBNAIL_BYTES = 12_000

/** The size that fits, without making a small picture larger. */
export function fit(width: number, height: number, longest: number) {
  const scale = Math.min(1, longest / Math.max(width, height))
  return { width: Math.max(1, Math.round(width * scale)), height: Math.max(1, Math.round(height * scale)) }
}

/** The largest square in the middle. */
export function middle(width: number, height: number) {
  const side = Math.min(width, height)
  return { x: Math.floor((width - side) / 2), y: Math.floor((height - side) / 2), side }
}

/**
 * Two small JPEGs in base64. Drawing the picture again also leaves out where it was taken.
 * Throws a message meant for the person who chose the file.
 */
export async function shrinkPhoto(file: Blob) {
  const picture = await createImageBitmap(file).catch(() => {
    throw new Error('This file could not be read as a photo. Choose a JPEG or PNG.')
  })
  try {
    let image: string | undefined
    for (const longest of [1200, 900, 600]) {
      const { width, height } = fit(picture.width, picture.height, longest)
      image = await draw(width, height, MAX_IMAGE_BYTES, (to) => to.drawImage(picture, 0, 0, width, height))
      if (image) break
    }
    const { x, y, side } = middle(picture.width, picture.height)
    const thumbnail = await draw(160, 160, MAX_THUMBNAIL_BYTES, (to) => to.drawImage(picture, x, y, side, side, 0, 0, 160, 160))
    if (!image || !thumbnail) throw new Error('This photo could not be made small enough. Try another one.')
    return { image, thumbnail }
  } finally {
    picture.close()
  }
}

/** Undefined when it stays too large even in low quality. */
async function draw(width: number, height: number, maxBytes: number, paint: (to: CanvasRenderingContext2D) => void) {
  const canvas = document.createElement('canvas')
  canvas.width = width
  canvas.height = height
  const to = canvas.getContext('2d')!
  // A JPEG has no transparency, and would show it as black.
  to.fillStyle = 'white'
  to.fillRect(0, 0, width, height)
  paint(to)
  for (const quality of [0.8, 0.65, 0.5, 0.35]) {
    const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', quality))
    if (blob && blob.size <= maxBytes) return toBase64(blob)
  }
}

const toBase64 = (blob: Blob) =>
  new Promise<string>((resolve, reject) => {
    const reader = new FileReader()
    reader.onload = () => resolve((reader.result as string).split(',')[1])
    reader.onerror = () => reject(new Error('This photo could not be read. Please try again.'))
    reader.readAsDataURL(blob)
  })
