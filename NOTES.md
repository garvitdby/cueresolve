# Notes

Updated 2026-12-26. Setup, test and migration commands are in `README.md`.

## Done
- Phase 0 is closed: built, deployed, and tried by the user on a computer and phone (confirmed 2026-12-26). Public repo: `garvitdby/cueresolve`.
- `phase-0-finish` was merged into `main` (5bea3f1, PR #1) on 2026-12-26; CI passed and the live site still worked afterwards.
- Phase 1 slice 1 is written on local branch `phase-1-identity`: Google sign-in (ASP.NET Core Identity), sign-out, same-origin check against CSRF, rate limits, sign-in required by default. Tried in a browser with a local stand-in for Google, including an API restart. Not yet tried with real Google; not pushed or deployed.
- Tests, 2026-12-26: API integration 22/22, Worker proxy 3/3, lint and web build passed.
- API live at `https://cueresolve-api.onrender.com`, 2026-12-23: `/health` 200; `/api/status` 403 without the secret, 200 with it.
- Website and proxy live at `https://cueresolve.garvitdubey.me`, last deployed 2026-12-23 from the code in 93f6c65. At 1280 and 375 px it shows a time read from Neon, with no sideways scrolling.
- Real Render cold start seen on the live page, 2026-12-23: 502s, waking message, then connected by itself after about 35 seconds.

## Next
1. The user creates the Google OAuth client and enters the ID and secret as secrets (steps in `README.md`): user-secrets locally, `Google__ClientId` and `Google__ClientSecret` on Render.
2. **Set the two Render variables before merging slice 1 into `main`**: the API refuses to start in production without them.
3. After deploy, sign in on the live site, restart the API in Render, and check the sign-in is still there.
4. Remaining Phase 1 slices: (2) organizations, roles, invites, tenant isolation, and the unit test project; (3) contacts with CSV import; (4) dashboard and activity log.

## Decisions made in chat
- Name: CueResolve. Subdomain: `cueresolve.garvitdubey.me`. Repo: public.
- Goal: resume project plus 1-3 real pilot theatre groups, at zero cost.
- Market: India first.
- Scope: production MVP, then ticketing. Patron CRM and fundraising only later, if wanted.
- Stack: .NET 10 + Postgres, instead of the brief's .NET 9 + SQL Server.
- The full plan (phases 0-8, "done when" tests, entities) was approved; its path is under Sources. It uses the old name `TheaterManager`.
- Recommended to the user, no objection: no licence file, so the code can be read but not freely reused.

## Technical decisions
- Keep EF Core and Npgsql on 10.x; the newest Npgsql provider targets .NET 11.
- TypeScript is pinned to 5.9 because openapi-typescript needs the 5.x compiler API.
- Browser traffic goes through the Worker so cookies are first-party. The Worker sends `X-Proxy-Secret`; the API refuses anything else except `/health`.
- Data Protection keys live in Postgres because Render wipes its disk on restart.
- Users are matched by Google account ID, never by email.
- New endpoints need sign-in unless marked `AllowAnonymous`. Requests that change data must be same-origin (`SameOriginMiddleware`).
- `/health` must not touch the database, or it would keep Neon awake.
- Local Postgres uses port 5434. Local and test databases run Postgres 18 to match Neon.

## Hosting settings
- **Render:** web service `cueresolve-api`, Docker, health check path `/health`. Free instance type, confirmed by the user 2026-12-26. The user was told to pick branch `main` and Singapore (same region as Neon); those two were not checked, nor was the auto-deploy setting. It does sleep when idle, but was still awake after 16 and 25 idle minutes on 2026-12-23, so allow hours when testing a cold start. Variables: `ConnectionStrings__Default`, `Proxy__Secret`; slice 1 adds `Google__ClientId`, `Google__ClientSecret`.
- **Render values must have no quotes around them.** Quotes most likely caused the failed first deploy ("Format of the initialization string", index 178).
- **Connection string:** Neon's direct (not pooled) connection in .NET format, plus `;GSS Encryption Mode=Disable` to silence a harmless Kerberos warning.
- **Cloudflare:** Worker name, domain and `API_ORIGIN` are in `web/cloudflare.config.ts`. `PROXY_SECRET` must equal Render's `Proxy__Secret`. Deploy from `web/`: `npx cf deploy --secrets-file ../.env.proxy` (`cf` is a project dependency, not a global command).

## Sources and access
- Brief: `D:\projects\Theater Management System Project Guide.pdf`.
- Plan: `~/.claude/plans/d-projects-theater-management-federated-bunny-of-41458567-d8e8-4b69-af99-2742fc412d52.md` (outside the repo).
- `.env.local`: Neon CLI credentials for the **production** branch. The .NET app does not read it.
- `.env.render`: the connection string for Render, tested against Neon from this PC.
- `.env.proxy`: the proxy secret. All three `.env.*` files are git-ignored; never print their values.
- `.neon`: Neon project link (git-ignored).
- Accounts: `gh` and `cf` are signed in on this PC. The user operates the Render dashboard.

## Later follow-ups
- Before Phase 6: the user finds 1-3 theatre groups; early contact can shape Phases 2-4.
- Phase 6 gate: fix the top pilot issues before starting ticketing; if pilots don't want ticketing, build what they ask for.
- Phase 7: needs a Razorpay test account. Live payments stay off until the user approves and an organizer finishes gateway onboarding. SignalR must work through the proxy.
- Any time: CI warns that its GitHub actions use the deprecated Node 20 runtime; update the action versions.
- Any time: the local folder is still `theater-manager`; rename it only outside a running session.

## Rules
- One phase at a time, each on its own feature branch. A phase ends when build and tests pass and the user has tried it.
- Ask before pushing to `main` or deploying.
- Zero cost: no paid APIs or add-ons. No payment card on Render: without one, passing 5 GB a month suspends the service instead of billing.
- Never commit `.env*` files or secrets.
- Commit with the GitHub no-reply address (already set for this repo), not the user's real one.
- Don't run `neon deploy`: `neon.ts` declares login and file storage the app doesn't use.
- Migrations run when the API starts, so a Render deploy changes the production database.

## Known bugs
None
