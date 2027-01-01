import { Link, Outlet, useLocation } from 'react-router'
import { AccountMenu } from './AccountMenu'
import { ErrorBoundary } from './ErrorBoundary'
import { OrganizationSwitcher } from './OrganizationSwitcher'

export function Layout() {
  const { pathname } = useLocation()
  return (
    <div className="flex min-h-dvh flex-col">
      <header className="bg-ink text-white print:hidden">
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
      <main className="mx-auto w-full max-w-5xl flex-1 px-5 py-10 sm:py-16 print:max-w-none print:p-0">
        <ErrorBoundary path={pathname}>
          <Outlet />
        </ErrorBoundary>
      </main>
    </div>
  )
}
