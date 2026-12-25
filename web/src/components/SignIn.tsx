import { useSearchParams } from 'react-router'
import { useSession } from '../api/useSession'

/** Appears once the server has answered, so the link never leads to a server that is still waking. */
export function SignIn() {
  const { data } = useSession()
  const [params] = useSearchParams()

  if (!data) return null
  if (data.user) {
    return (
      <p>
        Signed in as <span className="font-semibold break-words">{data.user.email}</span>.
      </p>
    )
  }
  return (
    <>
      {params.get('signIn') === 'failed' && (
        <p role="alert" className="mb-4">
          Google sign-in did not finish. Please try again.
        </p>
      )}
      <a
        href="/api/auth/google"
        className="inline-flex min-h-11 items-center rounded bg-cue px-5 font-semibold text-white"
      >
        Continue with Google
      </a>
    </>
  )
}
