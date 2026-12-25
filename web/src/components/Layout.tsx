import { Link, Outlet } from 'react-router'
import { AccountMenu } from './AccountMenu'

export function Layout() {
  return (
    <div className="flex min-h-dvh flex-col">
      <header className="bg-ink text-white">
        <div className="mx-auto flex min-h-16 max-w-5xl items-center justify-between gap-4 px-5">
          <Link to="/" className="text-lg font-semibold">
            CueResolve
          </Link>
          <AccountMenu />
        </div>
      </header>
      <main className="mx-auto w-full max-w-5xl flex-1 px-5 py-10 sm:py-16">
        <Outlet />
      </main>
    </div>
  )
}
