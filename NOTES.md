# Notes

Updated 2026-12-23. Setup, test and migration commands are in `README.md`.

## Done
- Phase 0 code is on `main` (3cb3679) in the public repo `garvitdby/cueresolve`; CI passed (api, web, secrets), 2026-12-22.
- Tests, 2026-12-22: API integration 5/5, Worker proxy 3/3.
- API is live on Render at `https://cueresolve-api.onrender.com`, checked 2026-12-22: `/health` 200; `/api/status` 403 without the secret or with a wrong one, 200 with it, returning Neon's time.
- Neon has the first migration applied (`20261222101737_InitialCreate`).
- Website and proxy are live at `https://cueresolve.garvitdubey.me`, deployed 2026-12-23 with the user's approval. The page shows a time read from Neon through the proxy, checked at 1280 and 375 px: no errors, no sideways scrolling.
- Waking state checked on the live page during a real Render cold start, 2026-12-23: 502s, waking message, then connected by itself after about 35 seconds, at both widths.

## Next
1. The user tries the live site on a computer and phone, and confirms in the Render dashboard that `cueresolve-api` is on the Free instance type (it does sleep, but stayed awake after 16 and 25 idle minutes on 2026-12-23).
2. Merge branch `phase-0-finish` (phone layout fix, already deployed, and these notes) into `main`; ask before pushing. Phase 0 is then closed.
3. Phase 1: Google sign-in, organizations, invites, roles, tenant isolation, contacts, activity log. Needs a Google OAuth client ID and secret from the user, entered as secrets. Add the unit test project here.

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
- `/health` must not touch the database, or it would keep Neon awake.
- Local Postgres uses port 5434. Local and test databases run Postgres 18 to match Neon.

## Hosting settings
- **Render:** web service `cueresolve-api`, Docker, health check path `/health`. The user was told to pick Free, branch `main` and Singapore (same region as Neon); those choices were not checked in the dashboard. Variables: `ConnectionStrings__Default`, `Proxy__Secret`.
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
- Phase 1, after deploy: sign-in must survive an API restart.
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
