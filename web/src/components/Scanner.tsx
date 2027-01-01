import decodeQR from 'qr/decode.js'
import { useEffect, useRef, useState } from 'react'
import { Button } from './Button'
import { useWakeLock } from './useWakeLock'

interface Props {
  /** Keeps the camera on without reading, so that going on does not have to start it again. */
  isPaused: boolean
  /** Called for every picture with a code in it, so often with the same one. */
  onText: (text: string) => void
}

const largestSide = 1080
const pause = 100

export function Scanner(props: Props) {
  const [attempt, setAttempt] = useState(0)
  return <Camera key={attempt} {...props} onRetry={() => setAttempt(attempt + 1)} />
}

function Camera({ isPaused, onText, onRetry }: Props & { onRetry: () => void }) {
  const video = useRef<HTMLVideoElement>(null)
  const [problem, setProblem] = useState('')
  const latest = useRef({ isPaused, onText })
  useEffect(() => {
    latest.current = { isPaused, onText }
  })
  useWakeLock()

  useEffect(() => {
    let isOver = false
    let stream: MediaStream | undefined
    let timer: number | undefined
    const player = video.current!
    const canvas = document.createElement('canvas')
    const context = canvas.getContext('2d', { willReadFrequently: true })!

    const look = () => {
      // The middle square, which is what the page shows.
      const side = Math.min(player.videoWidth, player.videoHeight)
      if (side > 0 && !latest.current.isPaused) {
        canvas.width = canvas.height = Math.min(side, largestSide)
        context.drawImage(player, (player.videoWidth - side) / 2, (player.videoHeight - side) / 2, side, side, 0, 0, canvas.width, canvas.height)
        let text: string | undefined
        try {
          text = decodeQR(context.getImageData(0, 0, canvas.width, canvas.height))
        } catch {
          // No code in this picture. The next one comes soon.
        }
        if (text) latest.current.onText(text)
      }
      timer = window.setTimeout(look, pause)
    }
    const start = async () => {
      try {
        // Small labels need the sharper picture.
        const opened = await navigator.mediaDevices.getUserMedia({
          video: { facingMode: 'environment', width: { ideal: 1920 }, height: { ideal: 1080 } },
        })
        stream = opened
        if (isOver) return opened.getTracks().forEach((track) => track.stop())
        opened.getVideoTracks()[0].addEventListener('ended', () => setProblem('The camera has stopped.'))
        player.srcObject = opened
        await player.play()
        if (!isOver) look()
      } catch (error) {
        if (isOver) return
        const isRefused = error instanceof DOMException && error.name === 'NotAllowedError'
        setProblem(isRefused ? 'The camera is not allowed here. Allow it for this site in your browser’s settings.' : 'The camera did not start.')
      }
    }
    void start()
    return () => {
      isOver = true
      window.clearTimeout(timer)
      stream?.getTracks().forEach((track) => track.stop())
    }
  }, [])

  return (
    <div>
      <video
        ref={video}
        muted
        playsInline
        aria-label="Camera picture"
        className={`aspect-square w-full max-w-sm rounded border border-line bg-ink object-cover ${problem ? 'hidden' : ''}`}
      />
      {problem ? (
        <div role="alert">
          <p className="font-semibold text-danger">{problem} You can always type the code from the label.</p>
          <Button look="secondary" onClick={onRetry} className="mt-3">
            Try the camera again
          </Button>
        </div>
      ) : (
        <p className="mt-2 text-ink-soft">Hold the label in the middle, about a hand’s width away.</p>
      )}
    </div>
  )
}
