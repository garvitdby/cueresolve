# Notes

Updated 2026-12-30. Setup, test and migration commands are in `README.md`.

## Done
- Phase 0, Phase 1 and Phase 2 slices 1 (productions, teams) and 2 (venues, calendar), PRs #1 to #7: live, each confirmed by the user, the last on 2026-12-29.
- Event form links to Productions when none is in progress (PR #8, 54c77d2): live 2026-12-29. The user hit the old dead end and worked around it; the new message itself has not been seen in a browser.
- Phase 2 slice 3a, calls, unavailable dates (single days, ranges, part of a day, every week) and conflict warnings (PR #9, 560c063): live and confirmed by the user, 2026-12-30.
- Phase 2 slice 3b, repeating events (PR #10, 547b6ac): live and confirmed by the user, 2026-12-30. No migration.
- Phase 2 slice 4a, My schedule and "Your next events" on the Overview: live since 2026-12-30 (pull request #11, merge ce611e3; website version 78731928). Confirmed by the user, 2026-12-30. No migration.
- Form fix: a failed background refresh no longer closes a half-filled form on Contacts, Productions, a production's page, Venues and the home page. Reproduced, then fixed and checked in local headless Edge, 2026-12-30; web tests 59/59, lint and build passed. Live since 2026-12-30 (pull request #12, merge 1a4672b; website version 483d7d7e).
- Phase 2 slice 4b, the private phone calendar link on My schedule: live since 2026-12-30 (pull request #13, merge 8828890; website version 8ffc17b9). Confirmed by the user, 2026-12-30. Migration `AddCalendarFeeds` adds one table. Tried in local headless Edge (375 px, and one link at 1200 px), and the file read with the Python `icalendar` library; all six code review findings are fixed.
- Phase 2 slice 5a, tasks in a production as a list and a board: built on local branch `phase-2-tasks`; not pushed, merged or live. Migration `AddTasks` adds one table. Tried in local headless Edge (1200 px and 375 px, also by keyboard); all six code review findings are fixed.
- Last tests, 2026-12-30, on slice 5a: unit 105/105, API integration 241/241, web 71/71, lint and build passed locally; CI has not run on it. CI on `main` passed at 8828890.
- Slice 4a was tried in local headless Edge with the stand-in for Google (Cast at 375 px, admin at 1200 px); both code review findings are fixed.
- Slice 3b was tried in local headless Edge with the stand-in for Google (1200 px and 375 px), including a change between check and save and a lost answer; both code review findings are fixed.
- Before release, slice 3a was tried in local headless Edge with a stand-in for Google (stage manager at 1200 px, Cast at 375 px), and the five code review findings were fixed.
- Last live checks, 2026-12-30: `/api/status` reports 8828890 and schema `AddCalendarFeeds`; the live page, scripts and styles matched the build; signed-out calls to the calendar link endpoints get 401, cross-site and direct API calls 403, a made-up link 404; the Worker's logs leave out the query string, checked with `cf o11y telemetry query`.
- Signed-in use on the live site can only be checked by the user.
- Staying signed in after an API restart: checked locally only, with the stand-in; not confirmed on the live site.

## Next
1. Release slice 5a, asking separately before the push and pull request, the merge (API first, it runs the migration) and the website deploy. Then 5b, "Your tasks" on the Overview.
2. Watch Neon's compute use for a week, until about 2027-01-07; if it climbs, lengthen the hour in `CalendarFeedCache`.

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
- Slice 3 (2026-12-29): the scheduler calls departments or single people from the team. Admins, production managers and stage managers see unavailable dates but not reasons; other members see neither. People enter their own dates, and those three roles can enter them for anyone. Repeats create separate events, not a linked series. The user approved the plan on 2026-12-29, released as 3a and 3b, and added dates that repeat every week ("unavailable every Monday").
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
- Unavailable dates are stored as days and clock times, not UTC, so weekly ones survive clock changes. `Unavailability.Overlapping` does the matching in memory; `Conflicts.Find` is the only conflict query.
- Calendar links: whatever ends one must run inside `CalendarFeedCache.ForgetAfter`, or the copy in memory keeps answering for an hour. The file must never hold other people's names, conflicts or reasons. The copy lives in one API process, so a second instance would need another way to drop it.
- A reason for being unavailable is only ever sent to the person. `ContactLinking.Unlink` erases reasons when a login leaves a contact, because a later merge or link would show them to someone else. Always unlink through it.
- `OverrideReason` counts only for the conflicts listed in `OverriddenConflicts`, so it never seems to cover a later one.
- `contactIds` left out of an event request means "unchanged"; the form leaves it out unless the calls were edited, so it cannot undo someone else's changes.
- Repeats (`RepeatEndpoints`): the check returns `conflictsSeen` per date and the save sends it back, so a reason never covers a conflict nobody saw. The page chooses the first event's ID, so a retry after a lost answer is refused instead of saving twice.
- Removing someone's last place in a production deletes their calls to its future events; past calls stay.
- Cancelling and restoring an event has its own endpoint, so it cannot undo someone else's edit, nor an edit a cancellation. Two people editing the same details still means the last save wins.
- Tasks: every member sees them; admins, production managers and stage managers edit them; the assignee can only change the status, through its own endpoint. An edit sends the task as the form opened it (`From`) and as it should be (`To`), and only the differences are applied, so two people editing one task do not undo each other.
- Leaving a production's whole team unassigns unfinished tasks; finished ones keep the name until reopened.
- The status menu saves arrow key choices only on Enter or on leaving it, because Windows reports every arrow press in a closed menu as a change.
- `ErrorBoundary` in `Layout` keeps the site usable when a page breaks, such as when a release replaced the calendar's separate code file.
- Tabs left open from before slice 2 have neither that nor a sentence for the new activity entries, so an old Overview tab can go blank until reloaded once events are scheduled.
- FullCalendar 7 (`@fullcalendar/react`) is loaded only on the calendar page. It does not combine a per-view `height` with `height="auto"`: the week view collapsed, so the height is chosen from the current view.
- Production dates are plain calendar dates (`DateOnly`); format them in UTC in the web app so they never shift.
- `ActivityAction` is stored by name, so rolling the API back to a version without a newer action would probably break the activity page (not tested).
- Expired activity is deleted when the API starts, not by a schedule, which would keep Neon awake.
- CsvHelper stays on 33.x: 34 is a rewrite with a different API.

## Hosting settings
- **Render:** web service `cueresolve-api`, Docker, health check path `/health`. Free instance type, confirmed by the user 2026-12-26. Region Singapore, same as Neon. It sleeps when idle, but was still awake after 16 and 25 idle minutes on 2026-12-23, so allow hours when testing a cold start; waking took about 35 seconds. On 2026-12-29 the site answered 502 several times before the first good reply, most likely while the API was waking; wait a minute and retry before suspecting the code. Variables: `ConnectionStrings__Default`, `Proxy__Secret`, `Google__ClientId`, `Google__ClientSecret`. A merge into `main` redeploys the API automatically (seen 2026-12-26, about a minute); the website is deployed by hand.
- **Check that new API code is really live before deploying the website.** On 2026-12-28 Render showed the merge deploy as Live, but the old code kept answering for over 10 minutes; Manual Deploy > Clear build cache & deploy fixed it. Cause unknown. Compare `commit` in `/api/status` with the merge commit (from Render's `RENDER_GIT_COMMIT`). `schemaVersion` cannot tell, because old code reads it from the same database. The merges of PR #4 to #10 switched over normally.
- For a minute or two after a website deploy, some requests still get the previous version, and new asset paths return the old index.html. Check again before suspecting the deploy.
- **Render values must have no quotes around them.** Quotes most likely caused the failed first deploy ("Format of the initialization string", index 178).
- **Postgres extension:** the calendar needs `btree_gist`; it is installed in production by the `AddSchedule` migration.
- **Connection string:** Neon's direct (not pooled) connection in .NET format, plus `;GSS Encryption Mode=Disable` to silence a harmless Kerberos warning.
- **Slow or stalled requests from this PC, 2026-12-28:** Cloudflare served `garvitdubey.me` and its subdomains from Paris or Marseille, while www.cloudflare.com came from Delhi. Requests took 1-7 seconds and a few timed out; Render called directly took about 0.4. The bare domain behaved the same, so it is routing and not the app. Check with `/cdn-cgi/trace` (`colo=`). Not known whether other networks, such as mobile data, get the same route. Retry a failed live check before suspecting the code.
- **Google:** Cloud project `cueresolve`. External, in Testing mode: only listed test users can sign in. Redirect URIs are in `README.md`.
- **Cloudflare:** Worker name, domain and `API_ORIGIN` are in `web/cloudflare.config.ts`. `PROXY_SECRET` must equal Render's `Proxy__Secret`. Deploy from `web/`: `npx cf deploy --secrets-file ../.env.proxy` (`cf` is a project dependency, not a global command).

## Sources and access
- Brief: `D:\projects\Theater Management System Project Guide.pdf`.
- Plan: `~/.claude/plans/d-projects-theater-management-federated-bunny-of-41458567-d8e8-4b69-af99-2742fc412d52.md` (outside the repo).
- Plan for Phase 2 slice 3: `~/.claude/plans/cueresolve-phase-2-slice-3-availability.md` (outside the repo). It still says weekly unavailability is left out; the user added it later, and it is built.
- Plan for Phase 2 slice 4: `~/.claude/plans/cueresolve-phase-2-slice-4-my-schedule.md` (outside the repo).
- Plan for Phase 2 slice 5: `~/.claude/plans/cueresolve-phase-2-slice-5-tasks.md` (outside the repo), approved 2026-12-30.
- `.env.local`: Neon CLI credentials for the **production** branch. The .NET app does not read it.
- `.env.render`: the connection string for Render, tested against Neon from this PC.
- `.env.proxy`: the proxy secret. All three `.env.*` files are git-ignored; never print their values.
- `.neon`: Neon project link (git-ignored).
- Accounts: `gh` and `cf` are signed in on this PC. The user operates the Render and Google Cloud dashboards.
- Local Google sign-in needs user-secrets (commands in `README.md`); none were set on this PC on 2026-12-30. Without them `/api/auth/google` returns 503. To test without real Google, point `Google__AuthorizationEndpoint`, `Google__TokenEndpoint` and `Google__UserInformationEndpoint` at a local stub; the tests use `FakeGoogle.cs`. The stub and browser script for slice 3a (`google.mjs`, `calls.mjs`) are in `%TEMP%\claude\s\304804608723\scratchpad\browser` (still there 2026-12-30, but may be cleaned up); they need the installed Edge and `playwright-core`. Run them against a separate database (`Database=callcheck`) and drop it afterwards.
- Local dev database (Docker container `cueresolve-db-1`, stopped on 2026-12-30; start with `docker compose up -d --wait`): held, when last used, test data, including the organizations "Rangmanch", "Productions Test" and "अस्मिता Theatre Group", and six "Calendar check …" ones made by the 2026-12-29 browser checks. Their admin, the stand-in user "Asha", can administer at most 10.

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
- Run suites that don't depend on each other side by side (unit, integration, web tests, lint, build) after one `dotnet build`; stop a locally running API first, because it locks the build files.
- CI runs only on pull requests and pushes to `main`, so open a PR to test a branch. It starts with `dotnet format --verify-no-changes`, which failed PR #9 at first; run it before pushing. On Windows it also reports every file with LF line endings, and filtering that noise hid real errors on PR #13: commit, then run it in a fresh `git clone -c core.autocrlf=false -c core.eol=lf` outside the repo with `end_of_line = lf` set, or let CI decide.

## Known bugs
- None known. Rule for pages that can hold an open form: return the load error only when there is no data, or a failed background refresh closes the form.
