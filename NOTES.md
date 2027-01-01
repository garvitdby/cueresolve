# Notes

Updated 2027-01-02. Setup, test and migration commands are in `README.md`.

## Done
- Phases 0 to 4 are live, PRs #1 to #23, each part confirmed by the user, the last on 2027-01-01.
- Phase 5 slice 5a, inventory (catalogue, photos, CSV import): PR #24 (66fbd80), live 2027-01-01, website version e73bc7cc; the user said all of it worked. Migration `AddInventory`.
- Phase 5 slice 5b, lending and reservations: PR #25 (42d1ef5), live 2027-01-02, website version 7e8c3847; the user said all of it worked on 2027-01-02. Migration `AddLending` adds the tables `ItemLoans` and `ItemReservations`. Left out: changing the due date of something that is out.
- Phase 5 slice 5c, labels, scanning and stock check: built on `phase-5-labels`, 2027-01-02, not released. Locally: API integration 362/362, web 127/127, unit 215/215, lint, types, build and format. Tried in headless Edge at 1200 px and 375 px with a simulated camera (`labels.mjs`); all codes of both label sizes were read back from the printed PDFs. `/code-review` found ten problems, all fixed; the fixes were not reviewed again.
- Last tests, 2027-01-02: CI passed on PR #25 and on `main` at 42d1ef5. On 5b, locally: API integration 348/348, unit 214/215 (only `Harmful_files_are_read_quickly`, see Rules), web 120/120, lint, types and format. Tried in headless Edge at 1200 px and 375 px (`lending.mjs`).
- Last live check, 2027-01-02: `/api/status` reports 42d1ef5 and schema `AddLending`; every live website file matched the build; signed-out calls (lending included) get 401, direct API calls 403.
- Code review findings of 3e, 4a, 4b, 4c, 5a and 5b were all fixed; the fixes were not reviewed again.
- Not verified, 5a: the user did not say whether a photo from an iPhone (HEIC) was among what worked.
- Not verified, Phase 4: the user said all of it worked, but not whether that included a real printer, the WhatsApp button or a real rehearsal.
- Not verified, show mode: the user said it worked on 2027-01-01, but not which parts they tried; open are a clicker, the screen staying on, a browser that blocks storage, and two saves at once.
- Not verified, script import: confirmed with short test scripts; the user was asked on 2027-01-01 to import one full English and one full Hindi script and answered only "it worked".
- Not verified, older: staying signed in after an API restart on the live site (checked locally only, with a stand-in for Google); the event form's link to Productions when none is in progress (PR #8) and the fix that refreshes an out-of-date cues page after a refusal (PR #18, no test either) have not been seen in a browser.

## Next
1. Release 5c (labels, scanning, stock check): built, reviewed and committed on the branch `phase-5-labels`, not pushed. Next are the PR, merge (migration `AddStockChecks`), deploy and live check, each with the user's OK.
2. After the deploy the user tries a printed label with a real phone: the phone's own camera app, the scanner in the app, and both label sizes. Only simulated so far.
3. Then 5d scene needs, on its own branch, with its own PR, `/code-review` and live check. Details are in the Phase 5 plan (see Sources).
4. Around 2027-01-07: the user checks Neon's compute hours in its dashboard (asked 2026-12-30). If phone calendars use too much, lengthen the hour in `CalendarFeedCache`.

## Open decisions
- Is the site faster on the phone with mobile data than on Wi-Fi? Asked 2026-12-28, not answered; it shows whether the slow Cloudflare route (see Hosting settings) is specific to the home connection.
- Is "Keep my email addresses private" on in the user's GitHub settings (Settings, Emails)? Asked 2027-01-01, not answered.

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
- Slice 4 (2026-12-30, plan approved): the phone calendar link shows only the member's own calls, from 30 days back; one link per person per organization, shown once. Left out: reminders, confirming attendance, one feed across organizations.
- Slice 5 (2026-12-30, plan approved): every member sees all tasks; admins, production managers and stage managers edit them; the assigned person changes only the status. Only people in the production's team can be assigned. Left out: dragging cards, reminders, comments, attachments. Released as 5a and 5b.
- Phase 3 (2026-12-31, plan approved): every member reads the published script; admins, production managers and stage managers import, correct, cast and add cues, and only they see drafts. Word and PDF files are not read (people paste the text). Old Hindi fonts get a warning, no conversion. Show mode runs on one device at a time. Never commit a user's own script: the repository is public.
- Phase 4 (2027-01-01, plan approved): a chosen scene may have a start time; people are called for their first scene, and any time can be changed by hand. Only signed-in people confirm or decline; managers can answer for others. Attendance and reports are for the three manager roles only. The shared call sheet shows full names, never phone numbers, and its link expires after the event.
- Phase 5 (2027-01-01, plan approved): identical things are one entry with a count and one label; the three manager roles edit items, crew also lend, take back and do the stock check, every member looks; each scene has a needs list, and a need without an item is still missing; one photo per item. Only people who can lend see who has an item; crew lend only to the production's team. The shared call sheet link does not change. Left out: prices, reminders, photos on shared links, scanning without a connection, numbers for identical pieces, and costume measurements, which are private and need a talk with a pilot group.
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
- Tasks: the status has its own endpoint, which the assignee may also use. An edit sends the task as the form opened it (`From`) and as it should be (`To`), and only the differences are applied, so two people editing one task do not undo each other.
- "Your tasks" shows five at most. `moveOwnTask` updates it at once, so it can be empty while `hasMore` is still true; the page then says the next ones are loading or failed, never that none are left.
- Scripts: `ScriptReader` (Domain, no database) guesses kinds and speakers by where and how often names stand, because Hindi has no capitals. The import page sends the text again with the names that are wrong, so they are read as part of the speech around them. It must stay fast on hostile files (`Harmful_files_are_read_quickly`): no pattern that scans ahead from every position, and no deep XML.
- Every source line is its own `ScriptLine`, because cues will hang on lines. Positions have gaps; when one is used up, `MakeRoom` renumbers and the page loads the script again.
- Edits answer with only the changed lines, and scripts count as fresh for five minutes, to spare Render's 5 GB a month. So whatever fails with 404 or 409 must invalidate the version query, or people keep seeing the old line.
- A published script is corrected in place and logged at most once an hour per person. A production keeps 10 published versions, each with its own cues; publishing another deletes the oldest replaced one, and the review page names it first. Importing deletes nothing, so a draft that is thrown away costs no history.
- Casting: a `Character` row exists only when there is something to store; everyone who speaks in the published script is a character anyway, matched by name without regard to capitals. So nothing has to be kept in step when lines change, except that renaming a speaker in the published script calls `CastingEndpoints.FollowRename`.
- A silent part hangs on the scene's heading line. Publishing copies them to the scenes with the same act and heading, and otherwise to the heading that `ScriptComparison` finds (`PlayScenes.Match`).
- The warning about one person in two parts of a scene counts only main parts, not understudies.
- Cues hang on a line of the published script and are always reached through it. Whatever changes lines must keep them in place: a split moves them (`CueEndpoints.FollowSplit`), and deleting or joining is refused where a cue would be lost or shifted. The database would delete them with the line, so the check comes first.
- New versions: `ScriptComparison` (Domain) matches lines by equal words in order, then by shared words (at least half). Headings are matched by the lines below them, because a new scene renumbers the later ones. A cue on a line that was split goes to its part; one in the middle of joined lines needs a place. Publishing copies every cue (`Carry`). A cue whose line is gone, or whose word to go on is gone from it, gets `LostLine` (the old line's text); its `LineId` is then only a line nearby, so never show it there. Only a change with `GivesPlace` clears it, so a page that does not know about it cannot.
- The review page sends the comparison's `State` when publishing; the API answers 409 when a line or cue changed since. Without it nothing is checked.
- Restoring an old version brings back the cues and silent parts it had; nothing is copied between the two. Only people who manage scripts can read old versions.
- Show mode is at `/show/<organization>/<production>`, outside `Layout`, and is opened with a page load. `public/show-sw.js` has the scope `/show/` only, so releases reach the rest of the site as before. A saved show opens from the device first, even online; the page then renews its stored code for the next opening, without asking the API, so that code too old for it is still replaced. So old code can meet new data and new code old data: `SavedShow` and `Show` may only be added to.
- What a show says never changes by itself, except when its copy belongs to someone else or access was lost. Saved scripts (`show-data`) and the page's code (`show-shell`) are deleted on signing out, and another person's scripts as soon as `useSession` or `fetchShow` sees who is signed in. Never put script text in `localStorage`, which is not cleared.
- To test show mode, build with `npx cf build --mode development` (local API) and run `npx vite preview`; the dev server cannot be saved for offline. Run `npm run build` before deploying.
- Call and scene times are stored as minutes on the clock from the event's start (`CallOffset`, `StartOffset`), so moving an event moves them. Always read them through `EventCall.StartsAt` or `WallClock.Add`, which handle a change of the clocks. Requests send only the call times that changed.
- Who the chosen scenes need is worked out in the web app (`sceneCalls.ts`) from the casting answer; the server only stores the result. What is on a saved event without its scenes explaining it counts as chosen by hand.
- `EventScene` copies the act and title. Publishing and restoring move the scenes of events that are not over (`EventScenes.Follow`); an event moved from the past to the future catches up when saved. A cut scene is never matched by its title, because another scene may have its number now.
- A conflict's key uses the other event's start, not the person's call time there, so an accepted conflict stays accepted.
- The call sheet (`CallSheetResponse`) is readable by anyone with a link: never add phones, emails, conflicts, reasons or answers to it. Members get the same sheet plus the event. Links work until a day after the event's end, worked out from the event, so moving an old event forward makes them work again.
- An answer (`EventCall.Reply`) is for one time and place. Whatever changes these must clear it through `EventCall.Answer`, except on events that are over, where answers are a record. Every answer sends the time and place the page showed, and gets a 409 when they changed.
- People's own answers are not in the activity log, and those a manager enters are there once an hour, because a whole cast answering would push out the rest.
- `EventDialog` must get the newest copy of its event (`latest`); its edit form keeps the copy it was opened with.
- Attendance and reports are only for `CanManageReports`. They have their own endpoints; the only trace elsewhere is `EventResponse.HasReport`, which is null for everyone else. The activity log gets one entry an hour, without names or text. A task made from a note is readable by every member, and the form says so.
- Reports open with the earliest call and are closed for cancelled events; clearing attendance always works. An event with attendance or a report cannot move to a later day that has not come, or to another production. A corrected date takes the actual times along.
- Changes to a report or note send what the field said when the edit began, and get a 409 if it says something else now. Unsaved report text is in `drafts.ts`, in memory only, because it can mention injuries; signing out clears it.
- Attendance taps are saved one after the other per person (`scope`), so the last one wins. Without a connection React Query holds them back, and the page says so.
- Inventory: an item's four-character `Code` is for labels and typing; it is random, unique in the organization and never changes. Photos are two JPEGs made in the browser (`shrinkPhoto.ts`, about 110 KB and 12 KB) in the table `ItemPhotos`; a new photo gets a new id, so browsers keep them. The planned `IFileStore` was left out, because it would have one implementation. At most 500 photos (about 55 MB) and 2,000 items per organization; look at the photo limit again if many groups join, because Neon's storage is shared.
- Labels: the code holds the short address `/I/<organization id without dashes>/<item code>` in capitals, because that needs fewer and larger squares; `LabelLink.tsx` turns it into the item's page. Printed labels depend on this address, so never change it. The package `qr` draws and reads, and is loaded only with the scanner and the label sheets. In simulated photos the small label was clearly harder to read when blurred or dark; the scanner asks the camera for 1920 x 1080.
- Stock check: a count is saved with the item's count, number lent and condition as the page showed them, and is refused when they differ now, so lending while someone counts cannot falsify it. Lending after that is fine; changing the item's count makes the count outdated, and accepting leaves it out. Accepting sends every change the page showed and is refused when the result differs. The ten latest finished checks are kept.
- Lending: an `ItemLoan` is either out or closed as a whole. When some pieces come back, `ItemLoan.Close` splits them off as their own entry, so what is out is the sum of the open ones and the rest is history. Lost pieces lower the item's count; the last one retires the item.
- Crew choose a borrower by their place in the team (`TeamEntryId`), because contact ids are never sent to them. Members who cannot lend see how many are out and until when, never who has them.
- `Claim.Shortage` (Domain) decides whether there are enough pieces on every day: loans and reservations count, and a production that takes what it reserved needs nothing more. Conflicts come back with a 200 and nothing is saved until the request names every one of them as accepted. Lending more than is here is always refused.
- The page chooses the ID of a loan or reservation, so a retry does not save it twice. Taking back sends how many were out on the page and gets a 409 when that changed.
- Photo requests have their own rate limit (`RateLimits.Photos`), because one list asks for hundreds.
- Both CSV imports share `CsvSheet.cs` and `CsvImport.tsx`. "Number" and "संख्या" are not read as counts, because they often head serial numbers.
- From/to edits share `StaleEdits.cs`.
- The server sends cues by number; only the web app knows the show order (`inShowOrder`), because it already has the script.
- `Dialog` closes in a layout effect, or the focus does not go back to what opened it. It also reopens itself when the browser forces it shut (Edge does on a second Escape), so a form that is saving is never hidden.
- Leaving a production's whole team unassigns unfinished tasks; finished ones keep the name until reopened.
- The status menu saves arrow key choices only on Enter or on leaving it, because Windows reports every arrow press in a closed menu as a change.
- Pages that can hold an open form return the load error only when there is no data; otherwise a failed background refresh closes the form.
- `ErrorBoundary` in `Layout` keeps the site usable when a page breaks, such as when a release replaced the calendar's separate code file.
- FullCalendar 7 (`@fullcalendar/react`) is loaded only on the calendar page. It does not combine a per-view `height` with `height="auto"`: the week view collapsed, so the height is chosen from the current view.
- Production dates are plain calendar dates (`DateOnly`); format them in UTC in the web app so they never shift.
- `ActivityAction` is stored by name, so rolling the API back to a version without a newer action would probably break the activity page (not tested).
- Expired activity is deleted when the API starts, not by a schedule, which would keep Neon awake.
- CsvHelper stays on 33.x: 34 is a rewrite with a different API.

## Hosting settings
- **Render:** web service `cueresolve-api`, Docker, health check path `/health`. Free instance type, confirmed by the user 2026-12-26. Region Singapore, same as Neon. It sleeps when idle, but was still awake after 16 and 25 idle minutes on 2026-12-23, so allow hours when testing a cold start; waking took about 35 seconds. On 2026-12-29 the site answered 502 several times before the first good reply, most likely while the API was waking; wait a minute and retry before suspecting the code. Variables: `ConnectionStrings__Default`, `Proxy__Secret`, `Google__ClientId`, `Google__ClientSecret`. A merge into `main` redeploys the API automatically (seen 2026-12-26, about a minute); the website is deployed by hand.
- **Check that new API code is really live before deploying the website.** On 2026-12-28 Render showed the merge deploy as Live, but the old code kept answering for over 10 minutes; Manual Deploy > Clear build cache & deploy fixed it. Cause unknown. Compare `commit` in `/api/status` with the merge commit (from Render's `RENDER_GIT_COMMIT`). `schemaVersion` cannot tell, because old code reads it from the same database. The merges of PR #4 to #25 switched over normally. An hour after the merge of #23 the API answered 502 and recovered within minutes, most likely waking up.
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
- Plan for Phase 3: `~/.claude/plans/cueresolve-phase-3-script-prompt-book.md` (outside the repo), approved 2026-12-31. Built differently from it: there is no `Script`, `Scene` or `Character` table yet. A scene is its heading line and a speaker is a name on lines; `Character` came with 3b and belongs to the production.
- Plan for Phase 4: `~/.claude/plans/it-worked-now-continue-snuggly-quiche-of-7b1057ee-df39-43fb-8d5a-ff791823c127.md` (outside the repo), approved 2027-01-01.
- Plan for Phase 5: `~/.claude/plans/cueresolve-phase-5-inventory.md` (outside the repo), approved 2027-01-01. Built differently from it: no `IFileStore`.
- `.env.local`: Neon CLI credentials for the **production** branch. The .NET app does not read it.
- `.env.render`: the connection string for Render, tested against Neon from this PC.
- `.env.proxy`: the proxy secret. All three `.env.*` files are git-ignored; never print their values.
- `.neon`: Neon project link (git-ignored).
- Accounts: `gh` and `cf` are signed in on this PC. The user operates the Render and Google Cloud dashboards.
- Local Google sign-in needs user-secrets (commands in `README.md`); none were set on this PC on 2027-01-01. Without them `/api/auth/google` returns 503. To test without real Google, point `Google__AuthorizationEndpoint`, `Google__TokenEndpoint` and `Google__UserInformationEndpoint` at a local stub; the tests use `FakeGoogle.cs`. The stub and browser scripts (`google.mjs`, `tasks.mjs`, `feed.mjs`, `mine.mjs`, `repeat.mjs`, `forms.mjs`) are in `%TEMP%\claude\s\903760239158\scratchpad\browser`, `own.mjs`, `more.mjs` and `script.mjs` in `%TEMP%\claude\s\699830324713\scratchpad\browser`, and `cast.mjs`, `cue.mjs` and `big.mjs` (a large show) in `%TEMP%\claude\s\005317644533\scratchpad\browser`, `calls.mjs` (scene calls), `sheet.mjs` (call sheets), `report.mjs` (reports), `inventory.mjs` (inventory) and `serve.sh` (starts the stand-in for Google, the API on the database `scenecheck` and the website) in `%TEMP%\claude\s\961609015576\scratchpad\browser`, `lending.mjs` (lending, with its own `serve.sh` on the database `lendcheck`) in `%TEMP%\claude\s\446012348125\scratchpad\browser`, and `show.mjs` (show mode; it starts and stops the built website itself), `versions.mjs` and `fixes.mjs` (3d) in `%TEMP%\claude\s\608760921482\scratchpad` (there on 2027-01-01, but may be cleaned up); they need the installed Edge and `playwright-core`. Beside the first folder, `all.sh` runs every suite side by side and `format.sh` does the clean format check. Run the scripts against a separate database (such as `Database=taskcheck`) and drop it afterwards; empty it after about 10 runs, because the stand-in admin "Asha" can administer at most 10 organizations. The API limits requests, sign-in included, so put bulk test data straight into the database and wait about a minute after a 429; `cue.mjs` stops at its last part, 400 cues, for this reason. Let the API answer once before starting two scripts together, or a sign-in can time out. Stopping the website's dev server can leave a `node` process on port 5173.
- Local dev database (Docker container `cueresolve-db-1`, running on 2027-01-01; otherwise start Docker Desktop, then `docker compose up -d --wait`): held, when last used, test data, including the organizations "Rangmanch", "Productions Test" and "अस्मिता Theatre Group", and six "Calendar check …" ones made by the 2026-12-29 browser checks. Their admin, the stand-in user "Asha", can administer at most 10.

## Later follow-ups
- Before Phase 6: the user finds 1-3 theatre groups; early contact can shape Phase 5.
- Phase 6 gate: fix the top pilot issues before starting ticketing; if pilots don't want ticketing, build what they ask for.
- Phase 7: needs a Razorpay test account. Live payments stay off until the user approves and an organizer finishes gateway onboarding. SignalR must work through the proxy.
- Before the pilot: publish the Google consent screen. Uploading a logo there would trigger Google's verification.
- Any time: CI warns that its GitHub actions (all `@v4`) use the deprecated Node 20 runtime; update the action versions.
- Any time: the local folder is still `theater-manager`; rename it only outside a running session.

## Rules
- One phase at a time, each on its own feature branch. A phase ends when build and tests pass and the user has tried it.
- Push, merge and deploy each need the user's OK; one OK covers only that step.
- Merge with `gh pr merge <number> --merge --match-head-commit <commit> --author-email "$(git config user.email)"`, so that the merge commit has the no-reply address too.
- Zero cost: no paid APIs or add-ons. No payment card on Render: without one, passing 5 GB a month suspends the service instead of billing.
- Never commit `.env*` files or secrets.
- Commit with the GitHub no-reply address (already set for this repo), not the user's real one.
- Don't run `neon deploy`: `neon.ts` declares login and file storage the app doesn't use.
- Migrations run when the API starts, so merging into `main` changes the production database.
- New required production settings must be saved in Render before the merge, or the API will not start.
- Run suites that don't depend on each other side by side (unit, integration, web tests, lint, build) after one `dotnet build`; stop a locally running API first, because it locks the build files.
- `Harmful_files_are_read_quickly` has a 5-second limit and often fails on this laptop on battery (8 to 21 seconds on 2027-01-01, also alone), but passed in CI on PRs #22 to #25. Let CI decide before suspecting the importer.
- CI runs only on pull requests and pushes to `main`, so open a PR to test a branch. It starts with `dotnet format --verify-no-changes`, which failed PRs #9 and #13 at first; run it before pushing. On Windows it also reports every file with LF line endings, and filtering that noise hid the real errors on PR #13: commit, then run it in a fresh `git clone -c core.autocrlf=false -c core.eol=lf` outside the repo with `end_of_line = lf` set, or let CI decide.

## Known bugs
- None
