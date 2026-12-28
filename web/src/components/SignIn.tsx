import { useSearchParams } from 'react-router'
import { useSession } from '../api/useSession'

/** Appears once the server has answered, so the link never leads to a server that is still waking. */
export function SignIn({ returnUrl = '/' }: { returnUrl?: string }) {
  const { data } = useSession()
  const [params] = useSearchParams()

  if (!data || data.user) return null
  return (
    <>
      {params.get('signIn') === 'failed' && (
        <p role="alert" className="mb-4">
          Google sign-in did not finish. Please try again.
        </p>
      )}
      <a
        href={`/api/auth/google?returnUrl=${encodeURIComponent(returnUrl)}`}
        className="inline-flex min-h-11 items-center rounded bg-cue px-5 font-semibold text-white"
      >
        Continue with Google
      </a>
    </>
  )
}
