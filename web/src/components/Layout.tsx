import { Link, Outlet } from 'react-router'

export function Layout() {
  return (
    <div className="flex min-h-dvh flex-col">
      <header className="bg-ink text-white">
        <div className="mx-auto max-w-5xl px-5 py-4">
          <Link to="/" className="text-lg font-semibold">
            CueResolve
          </Link>
        </div>
      </header>
      <main className="mx-auto w-full max-w-5xl flex-1 px-5 py-10 sm:py-16">
        <Outlet />
      </main>
    </div>
  )
}
