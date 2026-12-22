# Loqzen mobile: Assistant and By hand — design

**Date:** 2026-12-21
**Status:** Draft for William's review
**Screens:** https://claude.ai/artifact/8YufJJSKcmEEeBKARg5Yv5 (private to William until he shares it)
**Scope:** umbrella design for the mobile app. Each phase in section 12 gets its own plan.

"My call" marks a decision William has not made himself. Findings about today's code come from reading `origin/main` at `897fc5e` and the feature branches; nothing was run.

## 1. Intent

Today's forms and screens are built for a person to operate. William wants Loqzen built for an agent to operate, with people making the decisions. He also wants each person free to do the work themselves, and to switch at any time.

So the app has two ways of working over the same work:

- **Assistant:** the agent prepares, a person decides.
- **By hand:** the person opens lists, chooses and approves.

**Success looks like**
- An admin clears a normal day's approvals from one screen, without opening a form.
- Anything the assistant can prepare can also be done by hand, with the same rules and the same result.
- Switching takes one tap and loses nothing.
- Every change to a schedule, time off or timesheet names the person who approved it.

**Anti-goals:** a chat window bolted onto the old app; approvals so frequent that people tap without reading; two codebases that drift apart.

## 2. Decisions

From William:
- One Loqzen app that opens by role, not separate user and admin apps.
- Agent-first: the human is there for decisions.
- Both ways of working exist; each person picks and can switch any time.

Proposed in conversation, and William went ahead with it:
- At launch the assistant may act alone only to send reminders, ask people whether they can cover a shift, and prepare drafts. Changes to schedules, time off or timesheets need one tap from a person.

## 3. Approaches

| Approach | Trade-off | Result |
|---|---|---|
| **A. One action layer, two ways to use it.** Every job is a server action. Assistant and By hand call the same actions. | More backend work first. Rules, permissions and logs exist once. | **Picked (my call).** It is the only one where switching cannot lose work. |
| B. Add an assistant on top of today's screens. | Faster to show. Rules end up in two places and the agent has to imitate a person. | Rejected |
| C. Two apps, one per way of working. | Clean separation. Switching means changing apps, with double the store work. | Rejected |

## 4. How the two ways of working behave

### 4.1 The switch
- A two-part control, **Assistant | By hand**, stays at the top of the main screens.
- The choice is saved per person per company on the server, so it follows them to a new phone: `Person.WorkMode` (`assistant`, `manual`, or null for not chosen yet).
- First open after the update asks "How do you want to work?" once.
- Each decision has **Do it by hand**, which opens the matching manual screen already filled in. Manual screens have **Hand this to the assistant**. Both also change the mode.

### 4.2 What changes
| | Assistant | By hand |
|---|---|---|
| Admin or manager opens on | The next decision, one at a time, then what the assistant is working on | Lists with counts: time off, timesheets, lineup |
| Employee opens on | Shift and clock-in, offers to answer, "What do you need?" | Shift and clock-in, time off form, open shifts, week |
| Messages sent for you | Only those the company allows | None |
| Rules and permissions | Same | Same |

Clock-in and safety acknowledgments are the same in both and always need the person. Lineup is one shared screen.

### 4.3 Edge cases
- **Two admins in different modes.** An item belongs to the company, not to a person. The assistant prepares it if at least one person allowed to decide it is in Assistant. The first decision wins; the other person sees "Approved by Dana at 2:20 PM".
- **Switching to By hand while people have been asked.** Say how many replies are pending and offer **Keep waiting** (default) or **Cancel the requests**.
- **A foreman** sees their own clock-in first, then crew decisions.
- **Company switch.** An admin can turn the assistant off for the company; everyone then works by hand and the control is hidden.
- **AI service down.** Decisions still appear, because rules create them (section 7). Only typed requests stop, and the app offers the manual screen.
- **Offline.** Cached items are readable, decisions are disabled with "Connect to approve". Clock-in keeps its current behavior.

## 5. What exists today

**Reuse**
- `ScheduleValidationService`: overlap, rest, daily and weekly hours, consecutive days.
- `AvailabilityService`, `LineupCommitService` and the mobile Lineup screen on `feature/mobile-lineup-app`. Commit rechecks every rule at write time and returns `needs-confirmation` for warnings.
- `PushNotificationService`, English and Spanish strings, `AuditInterceptor`, `SafetyNotificationHostedService` as the pattern for background work.

**Must be fixed first**

| # | Finding | Effect |
|---|---|---|
| F1 | `ProcoreService` and `DailyReportService` look for `clock_in`/`clock_out`. Every writer found stores `clockin`/`clockout`. | Procore hours and daily report totals appear to find no punches. |
| F2 | Those two services take the crew from `ScheduleShift`. The web grid and Lineup write `Schedule`. | Even with F1 fixed, people can be missing. |
| F3 | `ScheduleShiftSummaryService` groups punches by UTC date. Punch times are real UTC instants. | In New York, a shift ending after 7 PM (8 PM in summer) splits over two days and disappears. |
| F4 | The same service uses one clock-in and one clock-out per day, in no fixed order. | Split shifts are wrong; a missing clock-out hides the day. |
| F5 | It always subtracts 30 minutes. Recorded breaks are ignored. | Hours can be wrong either way. |
| F6 | Approver IDs come from the client (`approverId`, `ApprovedBy`) and can be blank. | The approval record cannot be trusted. |
| F7 | Accepting a replacement changes only the request's status, for whatever `PersonId` is sent. | The shift stays with the original person. |
| F8 | Reading a replacement request returns 403 whenever manager approval for swaps is on, which is the default. | The flow is blocked for most companies. |
| F9 | A person without a matching `CompanyUser` passes no permission. | Those employees cannot request time off. |
| F10 | The Python MCP server falls back to a shared `API_AUTH_TOKEN` when a caller sends no token. | An outside caller could read with the server's rights. |
| F11 | Approving time off saves first, then deducts PTO and logs failures as a warning. | Time off can be approved with no deduction. |
| F12 | Submitting and approving a daily report use the same permission, a draft can be set straight to Approved, and crew hours go to Procore on submit, before approval. | Procore can receive hours nobody approved. |
| F13 | The kiosk app saves punches as `ClockIn`/`ClockOut`. The timesheet code compares them, case-sensitively, with `clockin`/`clockout`. | Kiosk punches appear to be missing from timesheets. |
| F14 | Time off hours are the clock time between the start and end dates. The phone shows 8 hours per weekday. | One day off counts as 0 hours, three days as 48. PTO balances can be wrong. |

## 6. Actions

One interface in the API, `IWorkAction`: `Key`, `PermissionKey`, `PrepareAsync`, `CommitAsync`. Prepare never changes business data. Commit rechecks permission and every rule, then writes in one transaction. Existing controllers move to these actions over time so the web gets the same rules.

| Action | Who | Highest level at launch |
|---|---|---|
| `clock-out.remind` | system | Do and tell |
| `cover.find` | `replacement-requests.read` | Do and tell |
| `cover.ask` | `replacement-requests.update` | Do and tell |
| `cover.answer` | the person asked | Person only |
| `time-off.request` | the person themselves | Person only |
| `time-off.decide` (with optional cover) | `timeoff-requests.approve`, plus `lineup.edit` when it assigns cover | Ask first |
| `lineup.prepare` | `lineup.edit` | Do and tell (a draft only) |
| `lineup.commit` | `lineup.edit` | Ask first |
| `timesheets.check` | `schedule-shift-summaries.read` | Do and tell |
| `timesheets.approve`, `timesheets.correct` | `shift-summary-approvals.update` | Ask first |

**Levels** are per company and action: **Don't do this**, **Ask me first**, **Do it and tell me**. "Ask first" actions are capped in code for launch, so a setting cannot raise them. Loosening the cap later is a separate decision.

**Own actions** (request time off, answer an offer, read own schedule) are authorized by the `personId` in the token matching the record, not by a role. This resolves F9 for employees.

## 7. The agent

Rules decide what needs attention, who can cover and whether something is safe. **AI is used only to understand typed or spoken requests and to phrase answers.** It never calculates hours, overtime or balances, and never commits.

### 7.1 What starts it
- **Events:** time off requested, shift opened, punch recorded, offer answered. Handled in the API after the change is saved.
- **Time:** missing clock-outs and tomorrow's lineup. One hourly Zapier schedule calls `POST /api/agent/run-due` with its own secret; the API works out which companies are due in their time zone. *My call*, following William's preference to run recurring work in Zapier. Opening Today also refreshes due items, so a missed Zap delays messages but hides nothing.

### 7.2 Finding cover
1. Start from `AvailabilityService`; drop anyone with a rule error.
2. Rank: no overtime or warning, has worked at this site, same crew, fewest hours this week. Ties by name.
3. Ask up to three people at once. The first yes is held for approval; the others are told it is taken only after approval.
4. Contact only between 7 AM and 9 PM local time. Someone who says no is not asked again for that shift.
5. Nobody available: the decision says so and offers approve with an open shift, or decline.

The limits of three people and 7 AM to 9 PM are my call.

### 7.3 Asking in words
The model receives the text, the caller's language, today's date and the actions this person may use. It returns an action key and arguments, or one clarifying question. The server validates both and shows a normal decision to confirm. Notes and names from the database are passed as data, never as instructions. Requests are rate-limited per person and capped per company.

The provider sits behind `IAssistantModel`. Choosing the provider and checking its price and data terms belongs to phase 5.

### 7.4 Planning a day, a week or chosen days

The person picks **Tomorrow**, **Next week** or **any set of days** on a two-week calendar. Both ways of working use the same selection.

**Assistant**
1. For each chosen day, start from the crew that worked the same weekday last week, per job site, with the site's default shift time.
2. Remove anyone with approved time off, a rule error or an inactive record. Fill the gap with the ranking in 7.2. The number of seats comes from the site's rule below. If there was no crew that weekday, the day stays empty and says so.
3. Check hours and consecutive days across the whole selection, including days already scheduled, not one day at a time.
4. Show each day with its sites. A day with a warning, such as overtime, or with an empty seat, needs a choice. **Publish ready days** publishes the rest and leaves that day as a draft.

**Seats per job site** (decided by William, 2026-12-21)

A seat is one place in a day's crew at a job site.

| Rule | When someone is missing |
|---|---|
| **Flexible seats** (default) | Replace the person **or remove the seat** for that day. The number of seats can also be changed per day. |
| **Fixed seats** | The seat must be filled. It cannot be removed, and the day does not publish until every seat has a person. |

- The assistant always looks for a replacement first. For a flexible seat it offers both: "Use Luis" or "Remove seat". For a fixed seat it offers other people, and says so when nobody is available.
- A missing person is never dropped silently: a flexible day with a gap also waits for a choice.
- A new flexible day starts with last week's number of seats for that weekday.
- When people are short, fixed seats are filled first (my call).
- Changing the number of fixed seats for a site needs `locations.update`. A foreman cannot do it (my call).
- Today's missing person follows the same rule: a flexible site can continue with one seat fewer; a fixed site needs a replacement.
- Storage: the rule and fixed number go in `Location.Settings` next to `defaultShift`; seats per day go in a new table `DaySeats` (`CompanyId`, `LocationId`, `Date`, `Count`, unique per site and date). The commit checks the rule on the server.
- Seats are counted, not typed by trade.

**By hand**
- Pick the days, the job site and the people. Each person shows whether they are free on all the chosen days, or which days they are off.
- **Use last week's crew** fills the list. Publishing skips a person only on days they cannot work, and names them. For fixed seats, days that are not full stay as drafts.

**Both**
- Publishing is always approved by a person. Each person gets one message listing all their new days, not one per day.
- Days already published are marked in the calendar. Changing one shows what changes before it is published.
- Up to 14 days at once at launch (my call).

**Backend work:** `lineup/commit` takes one `date` today. Add a request with several dates that calls the same per-assignment rules, returns results per day, and groups the notification. Publishing here sets the status to Published, whatever `AutoApproveShifts` says, because a person has just approved it; users who may only prepare save a draft.

### 7.5 Can one admin run the whole day?

Checked on 2026-12-21 against the web menu, the permission list and the API controllers. "Decision" means the assistant brings it to Today; "Ask" means the admin says it and confirms a prepared card. Every row also has a By hand screen.

| Daily task | How the assistant handles it | Backend today |
|---|---|---|
| See who is late or missing | Reminds the person, then a decision with someone who can cover | Late arrivals are worked out only in the web Overview page. No server check for a missing clock-in |
| Someone calls in sick today | Decision with cover | Works from `sick` events; needs cover actions |
| Time off and shift swaps | Decision with cover | Needs F6, F7, F8, F11 |
| Plan tomorrow, a week or chosen days | Lineup | Needs several days and crew rules |
| Approve or correct timesheets | Group decision, plus one per unusual day | Needs section 10 |
| Clock-ins outside the job site | Decision | Ready (`review-geofence`) |
| Approve daily reports and send to Procore | Decision per site | Needs F1, F2, F12 |
| Tell a site, a crew or everyone something | Ask | Ready (bulletins); check that targeting by crew exists |
| Safety talks | Ask to create; reminds people who have not confirmed | Create and tracking ready; reminder is new |
| Give someone a task | Ask | Task record exists; it has no due date and no notification |
| Add a person or send an invitation again | Ask | Ready, but needs an email address |
| Certifications about to expire | Asks the person for the new one 30 days before | List ready (`credentials/expiring`); reminder is new |
| Questions: hours, overtime, who is where | Ask | Ready (analytics, active sites); must use the calculator in section 10 |

**Not daily, stays on the web:** job sites, areas and cost codes, roles, company settings, kiosks, billing, the Procore connection, and uploading documents. If asked, the assistant says where to find them.

**Order in Today:** people missing now, then today's cover, then tomorrow, then approvals. A missing-person decision is sent as a push notification; approvals are not.

**If the only admin does not answer:** nothing is approved automatically. An urgent decision is sent again after 10 minutes, and to anyone else allowed to decide it (my call). A company with one admin has no backup, so onboarding should suggest adding a second person.

New actions: `attendance.check` and `safety.remind` and `credentials.remind` (Do and tell); `punch.accept-location`, `report.approve`, `message.send`, `safety.create`, `task.assign` and `person.invite` (Ask first). Each uses its existing permission.

## 8. Data

| Table | Purpose |
|---|---|
| `WorkProposal` | `Id`, `CompanyId`, `ActionKey`, `SubjectType`, `SubjectId`, `Status`, `Payload` (JSON), `Facts` (JSON codes and values, translated in the app), `Warnings`, `CreatedAt`, `ExpiresAt`, `DecidedByPersonId`, `DecidedByCompanyUserId`, `DecidedAt`, `RowVersion` |
| `WorkOffer` | One question to one person: `ProposalId`, `PersonId`, `Status` (sent, yes, no, cancelled, expired), times |
| `CompanyActionLevel` | `CompanyId`, `ActionKey`, `Level` |
| `Person.WorkMode` | The person's choice |

**Proposal status:** `preparing` → `waiting-reply` → `ready` → `approved` or `declined`; also `expired`, `superseded`, `failed`.

- One open proposal per subject and action (unique filtered index).
- If the facts change, the proposal is rebuilt. Approving an old version returns 409 and the app shows the new one with "This changed".
- Approval by hand closes the open proposal for the same subject.
- `RowVersion` and a commit id make a double tap safe.
- Proposals expire when the shift starts.

## 9. API

Under `api/companies/{companyId}`:

| Route | Purpose |
|---|---|
| `GET work/today` | Decisions this person may make, own offers, work in progress |
| `POST work/proposals/{id}/approve` · `/decline` | Decide, with `rowVersion` |
| `POST work/offers/{id}/answer` | Yes or no |
| `POST work/actions/{key}/prepare` · `/commit` | Used by manual screens |
| `POST work/ask` | Typed request to a proposal |
| `GET` · `PUT people/me/work-mode` | The switch |
| `GET` · `PUT work/levels` | Company rules; needs a new `assistant.manage` permission |

The approver always comes from the token.

## 10. Timesheets

One `WorkedTimeCalculator` replaces the separate calculations in summaries, analytics, daily reports and Procore.

- Order punches by time, pair each clock-in with the next clock-out, and assign the shift to the day it started in the job site's time zone.
- A clock-in with no clock-out appears as **missing**, never hidden.
- Recorded breaks are subtracted. With none recorded, subtract `AutoDeductBreakMinutes`, a new setting that starts at today's 30, and show the deduction. *My call: it keeps current behavior.* William should confirm the break rule with whoever is responsible for payroll.
- **An automatic clock-out can be approved** (William, 2026-12-21), one day at a time. It stays out of group approval, so someone looks at the time first.
- **The automatic break gets a start date** (William, 2026-12-21, phase 2). A new value applies from that date on; earlier days keep the old value and approved days stay approved. Until then, a change also affects past days and the settings page says so.
- Store the approved minutes. If punches change later, the day goes back to waiting with "Changed after approval".

**Nothing unusual** means: all punches paired, no automatic clock-out, no manual correction, no unreviewed location flag, no overtime, and start and end within 15 minutes of the schedule. Only these are approved as a group. The 15 minutes is my call.

## 11. Mobile

- **Structure:** `app/(tabs)/today.tsx`, `lineup.tsx`, `ask.tsx`, plus `app/work/...` for manual screens. Admin screens live under `components/screens/admin/` so they could be split out later.
- **Fewer screens:** the 13 tab files become three tabs per mode for admins. Bulletins, documents, safety and daily report open from Today when something needs attention, and stay reachable from Profile.
- **Look:** the approved web tokens (section 11.1), replacing the iOS blue theme.
- **Text:** English and Spanish through the shared string pipeline. New text says Loqzen; the "ShiftWork" wording in emails and the AI screen is corrected.
- **Accessibility:** 48 dp targets, screen reader labels, state never shown by color alone.
- **Removed:** the current keyword-matching AI tab.

### 11.1 Colors and critique (2026-12-21)

**Pátina replaces navy and amber (approved 2026-12-21).** Exact values for every app are in `Docs/brand/`. The web tokens keep their names, so only their values change.

Source of truth: `ShiftWork.Angular/src/styles/tokens.css` and the design system approved on 2026-11-08. Generate `ShiftWork.Mobile/styles/theme.ts` from it, so both apps change together.

| `theme.ts` key today | New token | Use on the phone |
|---|---|---|
| `primary` `#007AFF` | `--lz-navy-800` `#12463F` | Main button. Links use a new `link` key |
| new `link` | `--lz-link` `#0E6B62` | Links, checkboxes, focus ring |
| `primaryLight` | `--lz-rail-text` `#CFE6DC` | Top bar and current tab, with dark text. The bottom bar is white |
| new `copper` | `#A8481F` | Logo and clock out only |
| `background` `#F2F2F7` | `--lz-canvas` `#F5F9F7` | Page |
| `text` `#000000` | `--lz-ink` `#12322D` | Text |
| `muted` `#8E8E93` | `--lz-ink-soft` `#4A655F` | Secondary text |
| `success` `#34C759` | `--lz-success` `#1B7A5A`, text `--lz-success-ink` `#12634F` | Done. Clock in uses the main button color |
| `danger` `#FF3B30` | `--lz-danger` `#B0123B`, text `--lz-danger-ink` `#8E0E30` | Conflict, decline. Never clock out |
| `warning` `#FF9500` | `--lz-amber-ink` `#7C3313` on `--lz-draft-bg-1` `#FBE9DF` | Counts, draft |
| `info` `#5856D6` | `--lz-info-ink` `#0B5960` on `--lz-info-bg` `#E1F0F0` | Information |
| `border` | `--lz-line` `#D3E2DC`; input borders `--lz-open-border` `#5E7D74` | `--lz-line-strong` is only 1.7:1 on white, too faint for inputs outdoors |

**States** use the web schedule's language: striped copper with a dashed border means draft, pale green means published, a carmine border means a conflict, a dashed gray border means waiting. Each also has a word or icon, never color alone.

**Kept from the user app:** the large round clock button, dark patina to clock in and copper to clock out, tab icons, press feedback and haptics.

**Migration notes:** `colors.primary` is used 196 times for buttons, links and icons, so links must move to `link` by hand. At least 65 colors are written directly in screens (`#FF3B30` 22 times) and must become tokens. The app icon, splash screen and notification color are green `#1A6B47` and need the chosen logo in Pátina colors before store submission.

**Critique findings applied to the screens**

| Finding | Severity | Change |
|---|---|---|
| Amber was the main button, against the approved web rules | High | Main button is dark patina |
| Problems had a green check ("Pedro hasn't clocked in") | High | Red warning icon |
| No way back after approving with one tap | High | Undo |
| Two different Lineup screens, one leading to the other | Medium | One Lineup screen |
| The header used 137 px for a control people rarely touch | Medium | 74 px, with the switch beside the logo |
| Every second option was red, even "Not now" | Medium | Red only for Decline |
| By hand mixed waiting work and new work in nine equal rows | Medium | Two groups, with counts |
| Ask showed the text box last | Medium | Text box first |
| Nothing showed whether a day was draft or published | Medium | Draft and published states |
| Several targets were 44 px; the employee side had no tabs | Medium | 48 px; Today, Schedule, Profile |

**Undo:** the server holds an approval for 10 seconds before it writes or sends anything. Closing the app does not cancel it. Undo is not available after that; the change is made by hand.

### 11.2 Web themes (approved 2026-12-21)

Each person can choose one of four themes on the web: **Pátina** (default), **Azul**, **Chaleco** or **Musgo**. Values: `Docs/brand/angular-themes.css`.

| Changes with the theme | Never changes |
|---|---|
| Side menu, buttons, links, backgrounds, lines, plain text | Draft (striped copper), published (green), problems (carmine), information, time off, the logo |

- **Why states stay fixed:** two people must be able to say "the copper ones are waiting" and mean the same thing.
- **Where:** "My profile", as four options with a name and a color sample. It applies at once, without a Save button.
- **Saved** on `CompanyUser.Theme` (`patina`, `blue`, `vest`, `moss`; empty means `patina`), so it follows the person to any computer. A copy in the browser avoids a flash of the wrong colors while loading. An unknown value shows Pátina.
- **Who can change it:** only the person, for their own user. The API takes the user from the token.
- **How:** `data-theme` on the `<html>` element. Components keep using the same tokens.
- **Token to split first:** `--lz-amber` is used today both for menu icons (decoration) and for warning dots and charts (meaning). Menu icons and the brand icon tile move to a new `--lz-accent`. `--lz-amber` stays fixed.
- **Charts** read colors when they are drawn, so they must be redrawn when the theme changes.
- **Limits:** no more than four themes. No themes on the kiosk (shared) or in the mobile app for now. Emails, the website and app icons always use Pátina.

## 12. Phases

| Phase | Contents | Usable result |
|---|---|---|
| 1. Trustworthy records | F1–F8 and F11–F14, `WorkedTimeCalculator` | Correct hours, approvals and Procore totals on the existing web |
| 2. Roles and Lineup | API part of the November roles spec, own actions (F9), merge the Lineup branches, start date for the automatic break (section 10) | Lineup on the phone |
| 3. By hand | Action layer, manual screens, new look | Full approvals on the phone without AI |
| 4. Assistant | Proposals, offers, Today, attendance check, reminders, company rules, **the switch** | Both ways of working |
| 5. Ask | `work/ask`, provider choice, messages, tasks, invitations | One admin can run the whole day with the assistant |
| 6. Outside agents | MCP server rebuilt on the same actions (F10): read and prepare only; a person approves in the app | Customers' own agents can work with Loqzen |

**Web look, separate from phases 1 to 6:** (a) merge `feature/angular-design-system-screens`; (b) Pátina and the new logo on the web; (c) the four themes. It needs its own plan and does not hold back any phase.

By hand comes before Assistant because both need the same actions, and it gives the assistant a working fallback from its first day. F10 should be closed earlier by removing the shared token if the MCP server is reachable from the internet.

**Known merge work:** `feature/mobile-lineup-app` conflicts with main in one file; `feature/lineup-admin` in five.

## 13. Testing

- **Hours:** evening shift in New York, overnight, split shift, missing clock-out, recorded and automatic breaks, both daylight saving changes. The same input gives the same hours in summaries, analytics, daily report and Procore.
- **Same result both ways:** each action run from a proposal and by hand produces the same data and audit entry.
- **Switching:** in every proposal status, including with offers pending and with two admins in different modes.
- **Seats:** fixed seats one short, one over and full; a flexible gap filled and removed; a person off on one day; two sites competing for the same person.
- **Several days:** weekly hours across the selection, time off on one chosen day, a day with no crew last week, one failing day while the others publish, one message per person.
- **Safety:** wrong role, wrong company, stale version, double tap, and a capped action set to "Do it and tell me" are all refused.
- **A full day:** one admin account completes every row in 7.5 with the assistant, then the same day by hand.
- **Undo:** inside and after 10 seconds, and with the app closed.
- **Colors:** a test fails if a screen uses a color that is not a token; contrast of every text pair is at least 4.5:1.
- **Web themes:** contrast is tested for every text pair in all four themes; a test fails if a theme changes a state color; the choice survives signing out and using another browser; one person cannot change another person's theme.
- **All or nothing:** if assigning cover fails, the time off is not approved.
- **Ask:** a fixed set of English and Spanish requests, including text that tries to give the agent orders.

## 14. Measures

Median time from request to decision; share of decisions approved unchanged; decisions per admin per day; how many people stay in each mode; corrections after approval. A high approval rate with very fast taps is a warning sign, not a success.

## 15. Not included

Automatic approval of schedules, time off or timesheets; pay calculation; company setup, roles or billing on the phone; changes to the kiosk; separate store apps.

## 16. What a foreman sees

Decided by William on 2026-12-21: **a foreman sees only assigned job sites.** This replaces the company-wide rule of the November roles spec for foremen only. Admin, Manager, Office and Read only stay company-wide.

- Uses `UserLocationScope` and `lineup.all-locations` from the Lineup branches, which already work this way. The Supervisor / Foreman role does not get `lineup.all-locations`; the other management roles do.
- The limit covers everything with a job site: Today, Lineup, attendance, timesheets, location checks, daily reports, messages and tasks. It is enforced on the server.
- A foreman with no assigned site sees "Ask your manager to assign you a job site."
- For cover, a foreman sees who is free, but not where busy people are working: "At another site".
- Time off is decided by a foreman only when every affected shift is at an assigned site. Otherwise it goes to a manager (my call).
- An admin assigns sites on the web with the screen on `feature/lineup-admin`.
- `UserLocationScope` must be read by one shared service, not only by Lineup. The November roles spec needs an amendment before phase 2 is planned.

No open questions remain.
