import { useSession } from '../api/useSession'
import { OrganizationList } from '../components/OrganizationList'
import { ServerStatus } from '../components/ServerStatus'
import { SignIn } from '../components/SignIn'
import { SpikeMark } from '../components/SpikeMark'

export function Home() {
  const user = useSession().data?.user
  if (user) return <OrganizationList />

  return (
    <>
      <section className="relative max-w-3xl p-8 sm:p-12">
        <SpikeMark corner="top-left" />
        <h1 className="text-4xl leading-tight font-bold text-balance sm:text-6xl sm:leading-none">
          Everyone knows where to stand
        </h1>
        <p className="mt-5 max-w-prose text-lg text-ink-soft">
          Schedules, prompt books, props and call sheets for theatre groups, in one place.
        </p>
        <SpikeMark corner="bottom-right" />
      </section>
      <div className="mt-10 border-t border-line pt-5">
        <ServerStatus />
        <div className="mt-5 min-h-11">
          <SignIn />
        </div>
      </div>
    </>
  )
}
