# Notes

Updated 2026-12-28. Setup, test and migration commands are in `README.md`.

## Done
- Phase 0 is closed: tried by the user on a computer and phone, confirmed 2026-12-26. Merged in PR #1.
- Phase 1 slice 1, Google sign-in, is merged into `main` (e865cb4, PR #2) and live on Render and Cloudflare, 2026-12-26. The user confirmed that signing in on the live site worked.
- Tests, 2026-12-26: API integration 22/22, Worker proxy 3/3, lint and web build passed; CI on `main` passed.
- Live checks, 2026-12-26: `/api/status` reports migration `20261225193743_AddUsers`; a cross-site POST and a direct call to the API both get 403.
- Sign-in survives an API restart: checked locally only, with a stand-in for Google.
- Layout checked in a local browser at about 1036 px and 375 px, including a very long user name.
- Phase 1 slice 2, organizations, roles, invites and tenant isolation, is merged into `main` (8b258d6, PR #3) and live on Render and Cloudflare, 2026-12-28. The user confirmed that the live organizations page loads.
- Live checks, 2026-12-28: an unknown invite gets 404, an empty one 400, signed-out calls 401, cross-site and direct API calls 403.
- Tests, 2026-12-28: unit 23/23, API integration 63/63, Worker proxy 3/3, lint, format and web build passed.
- Slice 2 tried in a local browser with a stand-in for Google, at desktop width and 375 px: create, invite, join, role change, last-admin refusal, removal, dead link.

## Next
1. The user tries slice 2 live: create an organization, make a Cast link, join with a second Google account, which must be a listed test user.
2. Plan, then build slice 3 on local branch `phase-1-contacts` (only this notes update so far): contacts with CSV import, linked to a login when an invite is accepted.
3. Then slice 4: basic dashboard and activity log.

## Open decisions
- Asked, not reported back: on the live site, does the user stay signed in after Render's Manual Deploy > Restart service, and does sign-in work on their phone?

## Decisions made in chat
- Name: CueResolve. Site: `https://cueresolve.garvitdubey.me`. API: `https://cueresolve-api.onrender.com`. Repo: `garvitdby/cueresolve`, public.
- Goal: resume project plus 1-3 real pilot theatre groups, at zero cost.
- Market: India first.
- Scope: production MVP, then ticketing. Patron CRM and fundraising only later, if wanted.
- Stack: .NET 10 + Postgres, instead of the brief's .NET 9 + SQL Server.
- The full plan (phases 0-8, "done when" tests, entities) was approved; its path is under Sources. It uses the old name `TheaterManager`.
- Recommended to the user, no objection: no licence file, so the code can be read but not freely reused.
- One role per person per organization. Invite links are reusable up to a limit; Admin links admit one person. Production managers may handle invites except Admin ones; only admins change roles or remove members.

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

## Hosting settings
- **Render:** web service `cueresolve-api`, Docker, health check path `/health`. Free instance type, confirmed by the user 2026-12-26. Region Singapore, same as Neon. It sleeps when idle, but was still awake after 16 and 25 idle minutes on 2026-12-23, so allow hours when testing a cold start; waking took about 35 seconds. Variables: `ConnectionStrings__Default`, `Proxy__Secret`, `Google__ClientId`, `Google__ClientSecret`. A merge into `main` redeploys the API automatically (seen 2026-12-26, about a minute); the website is deployed by hand.
- **Check that new API code is really live before deploying the website.** On 2026-12-28 Render showed the merge deploy as Live, but the old code kept answering for over 10 minutes; Manual Deploy > Clear build cache & deploy fixed it. Cause unknown. `/api/status` cannot tell, because it reads the migration from the database: test an endpoint whose answer changed.
- **Render values must have no quotes around them.** Quotes most likely caused the failed first deploy ("Format of the initialization string", index 178).
- **Connection string:** Neon's direct (not pooled) connection in .NET format, plus `;GSS Encryption Mode=Disable` to silence a harmless Kerberos warning.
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
