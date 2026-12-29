# Notes

Updated 2026-12-29. Setup, test and migration commands are in `README.md`.

## Done
- Phase 0, skeleton (PR #1): the user tried it on a computer and phone, confirmed 2026-12-26.
- Phase 1 slice 1, Google sign-in (PR #2): live; the user confirmed sign-in works, 2026-12-26.
- Phase 1 slice 2, organizations, roles and invites (PR #3): live; the user confirmed the whole flow with a second Google account on a phone, 2026-12-28.
- Phase 1 slice 3, contacts, CSV import and linking on join (PR #4): live; the user confirmed it, 2026-12-28.
- Phase 1 slice 4, Overview and activity log (PR #5, 1473f1a): live; the user confirmed it, 2026-12-29. Phase 1 is closed.
- Phase 2 slice 1, productions and teams (PR #6, 8b70e4d): live; the user confirmed it, 2026-12-29.
- Phase 2 slice 2, venues and calendar (PR #7, 133ce1e): live; the user confirmed it, 2026-12-29. A follow-up (PR #8, 54c77d2, live) links the event form to Productions when none is in progress.
- Last tests, 2026-12-29, on slice 2: unit 81/81, API integration 158/158, web 48/48; lint, format, web build and CI on `main` passed.
- Slice 2 was tried in a local headless Edge with a stand-in for Google, at 1200 px (device clock in Los Angeles) and 375 px: add a venue, schedule, clash, overnight, cancel, reuse the slot, refused restore, filters, and the view as Cast.
- Last live checks, 2026-12-29: `/api/status` reports 133ce1e and schema `AddSchedule`; signed-out calls get 401, cross-site and direct API calls 403; the live page, scripts and styles matched the local build.
- Phase 1 slices 2-4 and Phase 2 slice 1 were also tried in a local browser with a stand-in for Google, partly at 375 px. Signed-in use on the live site can only be checked by the user.
- Staying signed in after an API restart: checked locally only, with the stand-in; not confirmed on the live site.

## Next
1. Slice 3 on local branch `phase-2-availability`, in two releases: 3a calls, unavailable dates and conflict warnings; 3b repeating rehearsals. The plan is written (path under Sources) and **waits for the user's approval**; no code before that.
2. Then slice 4 My schedule and a revocable phone calendar feed; slice 5 department tasks as a board and a list.

## Open decisions
- Is the site faster on the phone with mobile data than on Wi-Fi? Asked 2026-12-28, not answered; it shows whether the slow Cloudflare route (see Hosting settings) is specific to the home connection.

## Decisions made in chat
- Name: CueResolve. Site: `https://cueresolve.garvitdubey.me`. API: `https://cueresolve-api.onrender.com`. Repo: `garvitdby/cueresolve`, public.
- Goal: resume project plus 1-3 real pilot theatre groups, at zero cost.
- Market: India first.
- Scope: production MVP, then ticketing. Patron CRM and fundraising only later, if wanted.
- Stack: .NET 10 + Postgres, instead of the brief's .NET 9 + SQL Server.
- The full plan (phases 0-8, "done when" tests, entities) was approved; its path is under Sources. It uses the old name `TheaterManager`.
- Recommended to the user, no objection: no licence file, so the code can be read but not freely reused.
- One role per person per organization. Invite links are reusable up to a limit; Admin links admit one person. Production managers may handle invites except Admin ones; only admins change roles or remove members.
- Contacts: admins and production managers edit, stage managers view, everyone else sees only their own details without the private note. No emergency contacts. Import skips people already known and never changes them.
- Productions: every member sees every production and its team's names. Admins and production managers edit productions; stage managers also edit teams. Fixed department list plus an optional job title. Calendar comes before tasks.
- Calendar (2026-12-29): admins, production managers and stage managers edit events and venues; every member sees them. A called-off event is cancelled (stays visible, frees its venue) or deleted (for mistakes). Every event belongs to a production.
- Slice 3 (2026-12-29): the scheduler calls departments or single people from the team. Admins, production managers and stage managers see unavailable dates but not reasons; other members see neither. People enter their own dates, and those three roles can enter them for anyone. Repeats create separate events, not a linked series.
- Activity log: only admins and production managers see it, and entries are kept for one year.

## Technical decisions
- Keep EF Core and Npgsql on 10.x; the newest Npgsql provider targets .NET 11.
- TypeScript is pinned to 5.9 because openapi-typescript needs the 5.x compiler API.
- Browser traffic goes through the Worker so cookies are first-party. The Worker sends `X-Proxy-Secret`; the API refuses anything else except `/health`.
- Data Protection keys live in Postgres because Render wipes its disk on restart.
- Users are matched by Google account ID, never by email.
- New endpoints need sign-in unless marked `AllowAnonymous`. Requests that change data must be same-origin (`SameOriginMiddleware`).
- `/health` must not touch the database, or it would keep Neon awake.
- Local Postgres uses port 5434. Local and test databases run Postgres 18 to match Neon.
- Data that belongs to an organization implements `ITenantOwned`; it then gets its query filter, foreign key and save check automatically. Its endpoints go in the `/api/orgs/{organizationId}` group, where the isolation test finds them by itself.
- `ExecuteUpdate` and `ExecuteDelete` skip the save check, so use them only on filtered queries.
- Wrap multi-step changes in `db.InTransaction`; plain transactions fail because retries are on.
- Removing a member revokes all active invites; changing a role or leaving revokes the ones that person created.
- `Contact` is the record of a person; later features should point at contacts, not members or logins. `Contact.UserId` is set only while they are a member.
- A shared invite links a contact only when exactly one unlinked contact has the person's Google-verified email. A personal invite (`Invite.ContactId`) links that contact. Neither affects who can sign in.
- Changes that depend on each other call `db.LockOrganization` first inside `db.InTransaction`.
- Every endpoint that changes organization data calls `db.Record` before its own save, so the change and its log entry succeed or fail together; add an `ActivityAction` for new ones. Never put phones, emails, notes or tokens in an entry. Actions that change nothing are not recorded.
- Being in a production's team (`ProductionMember`) gives no access; access comes only from the organization role. Its endpoints are open to every member, so never return more about a person than the name.
- Anything that points at a contact must be moved in `ContactEndpoints.Merge` before the duplicate is deleted, or the cascade drops it silently.
- Event times are stored in UTC, but the API takes and returns the organization's clock time without an offset. Only the server converts (`WallClock`); the web app treats these times as UTC everywhere, so the device's time zone never matters.
- Double-booking is stopped by the constraint `EX_ScheduledEvents_Venue`, written as raw SQL in the `AddSchedule` migration because EF cannot describe it. The check in `EventEndpoints` only explains the refusal; it relies on `db.LockOrganization`, so every write to events must take that lock.
- Cancelling and restoring an event has its own endpoint, so it cannot undo someone else's edit, nor an edit a cancellation. Two people editing the same details still means the last save wins.
- `ErrorBoundary` in `Layout` keeps the site usable when a page breaks, such as when a release replaced the calendar's separate code file.
- Tabs left open from before slice 2 have neither that nor a sentence for the new activity entries, so an old Overview tab can go blank until reloaded once events are scheduled.
- FullCalendar 7 (`@fullcalendar/react`) is loaded only on the calendar page. It does not combine a per-view `height` with `height="auto"`: the week view collapsed, so the height is chosen from the current view.
- Production dates are plain calendar dates (`DateOnly`); format them in UTC in the web app so they never shift.
- `ActivityAction` is stored by name, so rolling the API back to a version without a newer action would probably break the activity page (not tested).
- Expired activity is deleted when the API starts, not by a schedule, which would keep Neon awake.
- CsvHelper stays on 33.x: 34 is a rewrite with a different API.

## Hosting settings
- **Render:** web service `cueresolve-api`, Docker, health check path `/health`. Free instance type, confirmed by the user 2026-12-26. Region Singapore, same as Neon. It sleeps when idle, but was still awake after 16 and 25 idle minutes on 2026-12-23, so allow hours when testing a cold start; waking took about 35 seconds. Variables: `ConnectionStrings__Default`, `Proxy__Secret`, `Google__ClientId`, `Google__ClientSecret`. A merge into `main` redeploys the API automatically (seen 2026-12-26, about a minute); the website is deployed by hand.
- **Check that new API code is really live before deploying the website.** On 2026-12-28 Render showed the merge deploy as Live, but the old code kept answering for over 10 minutes; Manual Deploy > Clear build cache & deploy fixed it. Cause unknown. Compare `commit` in `/api/status` with the merge commit (added in slice 3, from Render's `RENDER_GIT_COMMIT`). `schemaVersion` cannot tell, because old code reads it from the same database. The merges of PR #4 to #7 switched over normally.
- For a minute or two after a website deploy, some requests still get the previous version, and new asset paths return the old index.html. Check again before suspecting the deploy.
- **Render values must have no quotes around them.** Quotes most likely caused the failed first deploy ("Format of the initialization string", index 178).
- **Connection string:** Neon's direct (not pooled) connection in .NET format, plus `;GSS Encryption Mode=Disable` to silence a harmless Kerberos warning.
- **Slow or stalled requests from this PC, 2026-12-28:** Cloudflare served `garvitdubey.me` and its subdomains from Paris or Marseille, while www.cloudflare.com came from Delhi. Requests took 1-7 seconds and a few timed out; Render called directly took about 0.4. The bare domain behaved the same, so it is routing and not the app. Check with `/cdn-cgi/trace` (`colo=`). Not known whether other networks, such as mobile data, get the same route. Retry a failed live check before suspecting the code.
- **Google:** Cloud project `cueresolve`. External, in Testing mode: only listed test users can sign in. Redirect URIs are in `README.md`.
- **Cloudflare:** Worker name, domain and `API_ORIGIN` are in `web/cloudflare.config.ts`. `PROXY_SECRET` must equal Render's `Proxy__Secret`. Deploy from `web/`: `npx cf deploy --secrets-file ../.env.proxy` (`cf` is a project dependency, not a global command).

## Sources and access
- Brief: `D:\projects\Theater Management System Project Guide.pdf`.
- Plan: `~/.claude/plans/d-projects-theater-management-federated-bunny-of-41458567-d8e8-4b69-af99-2742fc412d52.md` (outside the repo).
- Plan for Phase 2 slice 3: `~/.claude/plans/cueresolve-phase-2-slice-3-availability.md` (outside the repo).
- `.env.local`: Neon CLI credentials for the **production** branch. The .NET app does not read it.
- `.env.render`: the connection string for Render, tested against Neon from this PC.
- `.env.proxy`: the proxy secret. All three `.env.*` files are git-ignored; never print their values.
- `.neon`: Neon project link (git-ignored).
- Accounts: `gh` and `cf` are signed in on this PC. The user operates the Render and Google Cloud dashboards.
- Local Google sign-in needs user-secrets (commands in `README.md`); not known whether the user has set them. Without them `/api/auth/google` returns 503. To test without real Google, point `Google__AuthorizationEndpoint`, `Google__TokenEndpoint` and `Google__UserInformationEndpoint` at a local stub; the tests use `FakeGoogle.cs`. The stub used for browser checks was a temporary file and may be gone.
- Local dev database (Docker container `cueresolve-db-1`, left running): holds test data, including the organizations "Rangmanch" and "Productions Test", and several "Calendar check …" ones made by the 2026-12-29 browser check.

## Later follow-ups
- Before Phase 6: the user finds 1-3 theatre groups; early contact can shape Phases 2-4.
- Phase 6 gate: fix the top pilot issues before starting ticketing; if pilots don't want ticketing, build what they ask for.
- Phase 7: needs a Razorpay test account. Live payments stay off until the user approves and an organizer finishes gateway onboarding. SignalR must work through the proxy.
- Before the pilot: publish the Google consent screen. Uploading a logo there would trigger Google's verification.
- Any time: CI warns that its GitHub actions (all `@v4`) use the deprecated Node 20 runtime; update the action versions.
- Any time: the local folder is still `theater-manager`; rename it only outside a running session.

## Rules
- One phase at a time, each on its own feature branch. A phase ends when build and tests pass and the user has tried it.
- Ask before pushing to `main` or deploying.
- Zero cost: no paid APIs or add-ons. No payment card on Render: without one, passing 5 GB a month suspends the service instead of billing.
- Never commit `.env*` files or secrets.
- Commit with the GitHub no-reply address (already set for this repo), not the user's real one.
- Don't run `neon deploy`: `neon.ts` declares login and file storage the app doesn't use.
- Migrations run when the API starts, so merging into `main` changes the production database.
- New required production settings must be saved in Render before the merge, or the API will not start.
- CI runs only on pull requests and pushes to `main`, so open a PR to test a branch.

## Known bugs
None
