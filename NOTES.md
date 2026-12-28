# Notes

Updated 2026-12-28. Setup, test and migration commands are in `README.md`.

## Done
- Phase 0 is closed: tried by the user on a computer and phone, confirmed 2026-12-26. Merged in PR #1.
- Phase 1 slice 1, Google sign-in, is merged into `main` (e865cb4, PR #2) and live on Render and Cloudflare, 2026-12-26. The user confirmed that signing in on the live site worked.
- Tests, 2026-12-26: API integration 22/22, Worker proxy 3/3, lint and web build passed; CI on `main` passed.
- Live checks, 2026-12-26: `/api/status` reports migration `20261225193743_AddUsers`; a cross-site POST and a direct call to the API both get 403.
- Sign-in survives an API restart: checked locally only, with a stand-in for Google.
- Layout checked in a local browser at about 1036 px and 375 px, including a very long user name.
- Phase 1 slice 2, organizations, roles, invites and tenant isolation, is merged into `main` (8b258d6, PR #3) and live on Render and Cloudflare, 2026-12-28. The user tried the whole flow live with a second Google account on their phone and confirmed that all of it worked.
- Live checks, 2026-12-28: an unknown invite gets 404, an empty one 400, signed-out calls 401, cross-site and direct API calls 403.
- Tests, 2026-12-28: unit 23/23, API integration 63/63, Worker proxy 3/3, lint, format and web build passed.
- Slice 2 tried in a local browser with a stand-in for Google, at desktop width and 375 px: create, invite, join, role change, last-admin refusal, removal, dead link.
- Phase 1 slice 3, contacts, CSV import and linking on join, is merged into `main` (73dca13, PR #4) and live on Render and Cloudflare, 2026-12-28. `/api/status` reports that commit; signed-out, cross-site and direct calls are refused. The user tried the CSV import and a personal invite live and confirmed that all of it worked.
- Tests for slice 3, 2026-12-28: unit 61/61, API integration 91/91, web 7/7, lint, format and web build passed.
- Slice 3 tried in a local browser with a stand-in for Google, partly at 375 px: import with Hindi names, repeat import, personal and shared links, merge, delete, Cast and stage manager views.
- Phase 1 slice 4, overview page and activity log, is merged into `main` (1473f1a, PR #5) and live on Render and Cloudflare, 2026-12-28. `/api/status` reports that commit; signed-out, cross-site and direct calls are refused; the live script is identical to the local build. Signed-in use on the live site is not confirmed yet.
- Tests for slice 4, 2026-12-28: unit 61/61, API integration 103/103, web 22/22, lint, format and web build passed.
- Slice 4 tried in a local browser with a stand-in for Google, partly at 375 px: next steps, import, invite, join, role change, removal, Show older, and the admin, stage manager and Cast overviews.
- Phase 2 slice 1, productions and teams, is merged into `main` (8b70e4d, PR #6) and live on Render and Cloudflare, 2026-12-28. `/api/status` reports that commit; signed-out, cross-site and direct calls are refused; the live script is identical to the local build. Signed-in use on the live site is not confirmed yet.
- Tests for Phase 2 slice 1, 2026-12-28: unit 73/73, API integration 123/123, web 33/33, lint, format and web build passed.
- Phase 2 slice 1 tried in a local browser with a stand-in for Google, partly at 375 px: long Hindi title, dates, one person in two departments, merge, removal, finishing, deleting, activity, and the admin, stage manager and Cast views.

## Next
1. The user tries the Overview live, on a computer and as Cast on a phone. That closes Phase 1.
2. The user tries productions and teams live, on a computer and as Cast on a phone.
3. The rest of Phase 2, one slice at a time, each planned first: slice 2 venues and calendar with double-booking blocked by the database; slice 3 unavailable dates, conflict warnings with an override reason, repeating rehearsals; slice 4 My schedule and a revocable phone calendar feed; slice 5 department tasks as a board and a list.

## Open decisions
None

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
- Production dates are plain calendar dates (`DateOnly`); format them in UTC in the web app so they never shift.
- Expired activity is deleted when the API starts, not by a schedule, which would keep Neon awake.
- CsvHelper stays on 33.x: 34 is a rewrite with a different API.

## Hosting settings
- **Render:** web service `cueresolve-api`, Docker, health check path `/health`. Free instance type, confirmed by the user 2026-12-26. Region Singapore, same as Neon. It sleeps when idle, but was still awake after 16 and 25 idle minutes on 2026-12-23, so allow hours when testing a cold start; waking took about 35 seconds. Variables: `ConnectionStrings__Default`, `Proxy__Secret`, `Google__ClientId`, `Google__ClientSecret`. A merge into `main` redeploys the API automatically (seen 2026-12-26, about a minute); the website is deployed by hand.
- **Check that new API code is really live before deploying the website.** On 2026-12-28 Render showed the merge deploy as Live, but the old code kept answering for over 10 minutes; Manual Deploy > Clear build cache & deploy fixed it. Cause unknown. Compare `commit` in `/api/status` with the merge commit (added in slice 3, from Render's `RENDER_GIT_COMMIT`). `schemaVersion` cannot tell, because old code reads it from the same database.
- **Render values must have no quotes around them.** Quotes most likely caused the failed first deploy ("Format of the initialization string", index 178).
- **Connection string:** Neon's direct (not pooled) connection in .NET format, plus `;GSS Encryption Mode=Disable` to silence a harmless Kerberos warning.
- **Slow or stalled requests from this PC, 2026-12-28:** Cloudflare served `garvitdubey.me` and its subdomains from Paris or Marseille, while www.cloudflare.com came from Delhi. Requests took 1-7 seconds and a few timed out; Render called directly took about 0.4. The bare domain behaved the same, so it is routing and not the app. Check with `/cdn-cgi/trace` (`colo=`). Not known whether other networks, such as mobile data, get the same route. Retry a failed live check before suspecting the code.
- **Google:** Cloud project `cueresolve`. External, in Testing mode: only listed test users can sign in. Redirect URIs are in `README.md`.
- **Cloudflare:** Worker name, domain and `API_ORIGIN` are in `web/cloudflare.config.ts`. `PROXY_SECRET` must equal Render's `Proxy__Secret`. Deploy from `web/`: `npx cf deploy --secrets-file ../.env.proxy` (`cf` is a project dependency, not a global command).

## Sources and access
- Brief: `D:\projects\Theater Management System Project Guide.pdf`.
- Plan: `~/.claude/plans/d-projects-theater-management-federated-bunny-of-41458567-d8e8-4b69-af99-2742fc412d52.md` (outside the repo).
- `.env.local`: Neon CLI credentials for the **production** branch. The .NET app does not read it.
- `.env.render`: the connection string for Render, tested against Neon from this PC.
- `.env.proxy`: the proxy secret. All three `.env.*` files are git-ignored; never print their values.
- `.neon`: Neon project link (git-ignored).
- Accounts: `gh` and `cf` are signed in on this PC. The user operates the Render and Google Cloud dashboards.
- Local Google sign-in needs user-secrets (commands in `README.md`); not known whether the user has set them. Without them `/api/auth/google` returns 503. To test without real Google, point `Google__AuthorizationEndpoint`, `Google__TokenEndpoint` and `Google__UserInformationEndpoint` at a local stub; the tests use `FakeGoogle.cs`.

## Later follow-ups
- Before Phase 6: the user finds 1-3 theatre groups; early contact can shape Phases 2-4.
- Phase 6 gate: fix the top pilot issues before starting ticketing; if pilots don't want ticketing, build what they ask for.
- Phase 7: needs a Razorpay test account. Live payments stay off until the user approves and an organizer finishes gateway onboarding. SignalR must work through the proxy.
- Before the pilot: publish the Google consent screen. Uploading a logo there would trigger Google's verification.
- Any time: CI warns that its GitHub actions use the deprecated Node 20 runtime; update the action versions.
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
