import { Link } from 'react-router'

export function NotFound() {
  return (
    <>
      <h1 className="text-3xl font-bold">This page does not exist</h1>
      <p className="mt-3">
        Check the address, or{' '}
        <Link to="/" className="text-cue underline">
          go to the home page
        </Link>
        .
      </p>
    </>
  )
}
