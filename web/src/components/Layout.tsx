import { Link, Outlet } from 'react-router'
import { AccountMenu } from './AccountMenu'
import { OrganizationSwitcher } from './OrganizationSwitcher'

export function Layout() {
  return (
    <div className="flex min-h-dvh flex-col">
      <header className="bg-ink text-white">
        <div className="mx-auto flex min-h-16 max-w-5xl flex-wrap items-center gap-x-4 gap-y-1 px-5 py-2">
          <Link to="/" className="text-lg font-semibold">
            CueResolve
          </Link>
          <OrganizationSwitcher />
          <div className="ml-auto min-w-0">
            <AccountMenu />
          </div>
        </div>
      </header>
      <main className="mx-auto w-full max-w-5xl flex-1 px-5 py-10 sm:py-16">
        <Outlet />
      </main>
    </div>
  )
}
