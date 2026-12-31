import { decodeText, isZip } from './decodeText'

export const maxScriptBytes = 2_000_000

/** Reads a script file as text. Throws a message meant for the person who chose the file. */
export async function readScriptFile(file: Blob): Promise<string> {
  if (file.size > maxScriptBytes) throw new Error('This file is larger than 2 MB. Paste the text instead.')
  const bytes = new Uint8Array(await file.arrayBuffer())
  const starts = (text: string) => [...text].every((letter, index) => bytes[index] === letter.charCodeAt(0))
  if (isZip(bytes) || starts('\u00d0\u00cf\u0011\u00e0')) {
    throw new Error('Word files cannot be read. Open it in Word, select all, copy, and paste the text here.')
  }
  if (starts('%PDF')) throw new Error('PDF files cannot be read. Open it, select all, copy, and paste the text here.')
  // Guessing another character set would turn Hindi into nonsense without anyone noticing.
  const text = decodeText(bytes)
  if (text === null) throw new Error('This file is not saved as Unicode text. Save it as UTF-8, or paste the text here.')
  return text
}
