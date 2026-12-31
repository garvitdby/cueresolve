import { decodeText, isZip } from './decodeText'

export const MAX_FILE_BYTES = 1_000_000

/** Reads a CSV as text. Throws a message meant for the person who chose the file. */
export async function readCsvFile(file: Blob): Promise<string> {
  if (file.size > MAX_FILE_BYTES) throw new Error('This file is larger than 1 MB. Split it into smaller files.')
  const bytes = new Uint8Array(await file.arrayBuffer())
  if (isZip(bytes)) {
    throw new Error('This is an Excel workbook. In Excel, choose Save As, then "CSV UTF-8", and use that file.')
  }
  // Excel's plain "CSV" format uses the computer's old character set.
  return decodeText(bytes) ?? new TextDecoder('windows-1252').decode(bytes)
}
