# Progress

Run `python scripts/progress.py` to refresh.

<!-- status:start -->
| Done | Step | Items | Status |
|---|---|---|---|
| [ ] | [Step 01: Confirm rules and prototype](docs/steps/01-rules-and-prototype.md) | 4/7 | IN PROGRESS |
| [ ] | [Step 02: Solution skeleton and delivery pipeline](docs/steps/02-delivery-pipeline.md) | 11/13 | IN PROGRESS |
| [x] | [Step 03: Sign-in and company isolation](docs/steps/03-tenancy-and-isolation.md) | 15/15 | DONE |
| [x] | [Step 04: Company setup, staff and branding](docs/steps/04-company-admin.md) | 13/13 | DONE |
| [x] | [Step 05: Customers, sites and ticket intake](docs/steps/05-customers-and-intake.md) | 18/18 | DONE |
| [x] | [Step 06: Technician capacity and attendance](docs/steps/06-technician-capacity.md) | 8/8 | DONE |
| [x] | [Step 07: Dispatch board and protected booking](docs/steps/07-protected-booking.md) | 14/14 | DONE |
| [x] | [Step 08: Mobile field workflow and pilot notifications](docs/steps/08-field-workflow.md) | 15/15 | DONE |
| [ ] | [Step 09: Operations pilot](docs/steps/09-pilot.md) | 5/9 | IN PROGRESS |
| [ ] | [Step 10: Warehouses and spare parts](docs/steps/10-inventory.md) | 12/13 | IN PROGRESS |
| [ ] | [Step 11: GST invoicing, payments and refunds](docs/steps/11-finance.md) | 10/14 | IN PROGRESS |
| [ ] | [Step 12: WhatsApp, SLA alerts and recurring work](docs/steps/12-messaging-and-automation.md) | 6/12 | IN PROGRESS |
| [ ] | [Step 13: Dashboard and exports](docs/steps/13-reports.md) | 8/9 | IN PROGRESS |
| [ ] | [Step 14: Security, performance and recovery](docs/steps/14-production-readiness.md) | 5/10 | IN PROGRESS |
| [ ] | [Step 15: Rollout and support](docs/steps/15-rollout.md) | 5/8 | IN PROGRESS |
<!-- status:end -->
## Field service enhancements

[Research and rationale](docs/automation-research.md). These additions use existing permissions and do not authorize any live activation.

- [x] F00 Compare three public implementations and identify repeated manual work.
- [x] F01 Search loaded tickets by reference, issue or address.
- [x] F01 Filter by priority and ownership with counts and one-click reset.
- [x] F02 Retrieve recent service history scoped to the current company and site.
- [x] F02 Rank similar issues locally and flag possible open duplicates.
- [x] F02 Suggest category, skill requirements and estimated minutes with source evidence and review before saving.
- [x] F03 Generate a local extractive handover from ticket history with source positions.
- [x] F03 Show the current response or resolution deadline and next review in the handover.
- [x] F04 Provide live visit closeout checks and actionable feedback for missing information.
- [x] F04 Reuse recorded parts in a technician-reviewed work summary without changing stock.


## Dispatch planning

[Research and scope](docs/dispatch-research.md)

- [x] F05 Review public calendar and field-service implementations against the dispatch workflow.
- [x] F06 Search unassigned jobs and booked visits across reference, issue, skill and area without hiding reassignment alerts.
- [x] F06 Show unassigned demand, booked minutes and distinct bookings in the selected range.
- [x] F06 Compare technician workloads and sort by booked minutes.
- [x] F07 Switch between the grid and a chronological agenda with local day totals and overnight splits.
- [x] F07 Open a visit from the agenda and move it using the existing protected booking form.
- [x] F07 Jump to the current company date and clear dispatch filters.
- [x] F08 Compare openings chronologically across technicians and narrow to one technician.
- [x] F08 Pick the first or last fitting start and preview the actual visit end.
- [x] F08 Invalidate outdated suggestions when inputs change and explain empty results.
- [x] F09 Separate layout controls and opening filters, and verify narrow-screen appointment choices.

## Release hold and remaining evidence

The local implementation exception in [DECISIONS.md](docs/DECISIONS.md) covers synthetic engineering only. Keep staging, live delivery, stock consumption, payments and auto-booking disabled. Use [release evidence](docs/release-evidence.md) and the [rollout checklist](docs/rollout.md) for verification.

| Step | What must still happen |
|---|---|
| 01 | Pilot leads supply observations and anonymized forms, begin registrations and approve exception ownership. D01–D13 are approved. |
| 02–04 | Resolve D16, obtain deployment approval, verify staging and revisit the estimate. Register Entra, verify real MFA claims, invitation onboarding and revocation against live sessions. |
| 08–09 | Register the sender and verify real receipt with consent. Agree retention, collect four weeks of baseline data, train both pilots, review incidents and obtain written acceptance. |
| 10 | Reconcile a physical count before enabling consumption. |
| 11 | D18 requires adviser examples and approved invoice fields before private PDF generation and secure billing delivery. D17 requires a confirmed provider for status lookup before retry and daily statement reconciliation. Signed notice intake alone cannot settle funds. Obtain tax and finance approval. |
| 12 | Confirm D17, company senders, templates, allowed fields, consent evidence and fallback permissions. Implement and verify WhatsApp preview, send-time consent, callback history and outage recovery. Test ranking on approved pilot data with dispatchers before enabling automatic bookings. |
| 13 | Finance must approve billed and cash totals separately. |
| 14 | Approve Testcontainers adoption for the real PostgreSQL suite, complete manual accessibility checks, verify deployed encryption, logging, access revocation and alert routing, and settle D19 including financial exceptions before implementing deletion. Resolve outstanding CI failures and critical defects before clearance. |
| 15 | Rehearse rollback in approved staging, obtain written sign-off, then monitor one authorized company for a full business day before expansion. |

## Work log
- 2026-12-26 S01-T3 · awk matrix column check and PRD review passed
- 2026-12-26 S01-T4 · awk transition table check and lifecycle review passed
- 2026-12-26 S01-T5 · node --check prototype/demo.js and python tests/prototype.py passed
- 2026-12-26 S01-V1 · python tests/prototype.py at 360 and 1280 px passed
- 2026-12-26 S01-T2 · Owner approved D01–D13. Verified 13 approved and 6 pending decisions. Provider registrations outstanding.
- 2026-12-26 S01 · progress check passed, human review pending
- 2026-12-26 S02-T1 · dotnet build, test and format passed
- 2026-12-26 S02-T3 · docker compose up --wait and sh scripts/check-db.sh passed
- 2026-12-26 S02-T2 · npm build and route test passed
- 2026-12-26 S02-T4 · secret mode check, dotnet build and test passed
- 2026-12-26 S02-T5 · live API curl and python tests/api.py passed
- 2026-12-26 S02-T6 · API tests, client generation, Angular build and tests passed
- 2026-12-26 S02-T8 · repeat migration, two-worker replay and dotnet test passed
- 2026-12-26 S02-V2 · sh scripts/smoke.sh passed
- 2026-12-26 S02-T7 · sh scripts/verify.sh passed in isolated checkout
- 2026-12-26 S02-T9 · shell syntax and local verification script passed
- 2026-12-26 S02-V1 · local sh scripts/verify.sh passed on fresh GitHub clone 35ab2ae with empty DB and clean working tree. Hosted Actions run unverified
- 2026-12-26 S03-T1 · migration, build and 2 unit tests passed
- 2026-12-26 S03-T4 · T5 T6 V3 V4 sh scripts/isolation.sh passed on disposable PostgreSQL
- 2026-12-26 Auth · S03-T2 partial, API and Angular tests passed. Live Entra verification pending
- 2026-12-26 S03-T3 · sh scripts/verify.sh passed including 6 session and isolation tests
- 2026-12-26 S03-V1 · sh scripts/isolation.sh passed with 7 tests
- 2026-12-26 S04-T1 · dotnet build, isolation suite, API contract generation and Angular build and tests passed
- 2026-12-26 S04-T4 · dotnet build, isolation suite, API contract generation and Angular build and tests passed
- 2026-12-26 S04-T5 · dotnet build, isolation suite, API contract generation and Angular build and tests passed
- 2026-12-26 S04-T7 · dotnet build, isolation suite, API contract generation and Angular build and tests passed
- 2026-12-26 S04-T8 · sh scripts/verify.sh passed including browser fixture for T9 and V3
- 2026-12-26 S04-T2 · sh scripts/verify.sh passed including settings isolation, calendar persistence and stale edit checks
- 2026-12-26 S04-T3 · sh scripts/verify.sh passed including browser preview and contrast tests
- 2026-12-26 S05-T1 · dotnet build, isolation tests, API checks and Angular build and tests passed
- 2026-12-26 S05-V3 · dotnet test tests/Unit passed
- 2026-12-26 Intake · dotnet build, isolation tests, API checks and Angular build and tests passed
- 2026-12-26 S05-T10 · sh scripts/verify.sh passed with 5 unit, 13 integration, 2 Angular tests and Playwright fixture journey
- 2026-12-26 Workforce · dotnet build and 8 unit tests passed
- 2026-12-26 S06-T5 · dotnet build, isolation tests, API checks and Angular build and tests passed
- 2026-12-26 S06-T3 · dotnet build, isolation tests, API checks and Angular build and tests passed
- 2026-12-26 S06-T4 · dotnet build, isolation tests, API checks and Angular build and tests passed
- 2026-12-26 S06-T6 · sh scripts/verify.sh passed with 8 unit, 16 integration, 3 Angular and browser checks
- 2026-12-26 S06-G1 · dotnet build, whitespace check, migration and 16 integration tests passed including retroactive schedule regression
- 2026-12-26 S07-T1 · dotnet build, format and 20 isolation tests passed, including direct SQL range conflicts
- 2026-12-26 S07-T4 · dotnet build, isolation tests, API checks and Angular build and tests passed
- 2026-12-26 S07-T9 · Dispatch API and leave/revocation triggers passed all 21 isolation tests. Manager alert UI pending.
- 2026-12-26 S07-T7 · dotnet build, 8 unit and 21 isolation tests passed for multi-skill availability, buffers, ranking and move alternatives.
- 2026-12-26 S07-T8 · npm run build, Angular tests and sh scripts/smoke.sh passed including Playwright keyboard booking, drag move and retained conflict input
- 2026-12-26 S07-G1 · sh scripts/verify.sh passed with 20 API races, 20 failed moves, 20 leave races and 20 direct database races. 8 unit, 21 integration and 3 Angular tests plus browser and worker smoke checks passed.
- 2026-12-26 S08-T1 · dotnet build, 8 unit, 21 isolation, 3 Angular tests and Playwright smoke passed including technician reassignment.
- 2026-12-26 S08-T2 · S08-T4/T6/V1/V4 · dotnet build, 8 unit and 22 isolation tests, Angular build and 3 tests, scripts/smoke.sh passed with interrupted phone request and identical retry.
- 2026-12-26 S08-T3 · sh scripts/verify.sh passed with 8 unit, 22 integration, 3 Angular and browser tests. Local scanner protocol fixture only. Crash orphan recovery pending.
- 2026-12-26 S08-T7 · S03-T10 · dotnet build, 8 unit and 23 PostgreSQL integration tests passed including stale leases, retry delay and repeated delivery.
- 2026-12-26 S08-T8 · dotnet build, 8 unit and 23 integration tests including two WebSocket connections, 3 Angular tests and browser smoke passed.
- 2026-12-26 S08-T9 · S08-T10/V3 · 9 unit, 24 database integration and 3 Angular tests passed. Browser smoke and simulated ACS timeouts passed. Live sends disabled.
- 2026-12-26 S08-T5 · S08-V2/G1 · dotnet build, 9 unit and 24 isolation tests passed, including two visits through manager resolution, scanner fixture and worker process restart. No pilot data or live delivery used.
- 2026-12-26 S09-T1 · S09-V1 · 9 unit, 25 database integration and 3 Angular tests passed, including synthetic imports for two companies. Browser preview and worker restart passed.
- 2026-12-26 S09-T2 · S09-V2 · Release build, 9 unit, 25 isolation, booking races, worker restart and restore passed. Local backup checksum and monitor passed. Production backup schedules, linked volume rehearsal and alerting pending.
- 2026-12-26 S09-T5 · dotnet build, 9 unit, 25 PostgreSQL integration, 3 Angular tests, browser and recovery passed including empty sample, return visit and future completion rejection.
- 2026-12-26 S05-T11 · S05-T4/T5/G1 · 9 unit, 25 integration and 3 Angular tests, browser intake and worker smoke passed. Verified scoped grant, invalid type, retry and cross-company denial.
- 2026-12-26 S05-T6 · S05-T8/T9/V5/V6 · sh scripts/verify.sh and Release checks passed with 9 unit, 25 integration and 3 Angular tests, browser and isolated recovery.
- 2026-12-26 S04-T6 · Release build and format passed. 9 unit and 25 integration tests passed including active SignalR revocation, next-request denial, worker restart and recovery.
- 2026-12-26 S09-T3/T4 preparation · Added pilot record, training rehearsal and baseline worksheet. No human gate confirmed. python scripts/progress.py --check passed.
- 2026-12-26 S03-T7 · Release build, format and 26 integration tests passed including schema validation as sg_runtime.
- 2026-12-26 S03-T8 · Release build, format, 9 unit and 27 integration tests passed including denial log inspection, role and scoped lookup checks.
- 2026-12-26 S03-T9 · Build and format passed, 9 unit, 27 integration and 3 Angular tests passed plus Playwright download, worker restart and restore. Downloads are no-store.
- 2026-12-26 S10 · Build, 9 unit, 28 integration and 3 Angular tests, browser, migration and worker recovery passed. Five-valve workflow, last-unit contention and replay verified. Scheduled freeze mismatch drill and physical count pending.
- 2026-12-26 S11 · 9 unit, 29 integration and 3 Angular tests plus browser and restore passed. Synthetic two-visit billing, competing issue, payment replay, credit and refund verified. External finance gates pending.
- 2026-12-26 S12 · Build, 9 unit, 30 integration, duplicate threshold SQL drill, Angular tests, browser and restore passed. Dispatcher runs catch-up manually. Auto-booking and WhatsApp remain off.
- 2026-12-26 S13 · Build, unit, 30 integration, Angular and browser checks passed. Verified reopened flag, first visit, INR 900 taxable and 1062 cash, CSV cutoff and cross-company isolation. Full combined fixture and sign-off pending.
- 2026-12-26 S14 · verify.sh and isolation.sh passed. 100 concurrent sessions, 100k synthetic tickets, 467.3 ms list p95. Restore took 3 seconds. Tooling advisories and staging gates remain open.
- 2026-12-26 S15 · release-test.sh build, 9 unit, 32 integration, 3 Angular passed. Release smoke.sh passed after correcting the browser locator. Staging rollback and owner approval remain open.
- 2026-12-26 S03 · S03-V2 format, build, unit and isolation.sh passed including foreign company stream and CSV, evidence and record denials. CI enabled for main. Hosted run pending.
- 2026-12-26 S04 · S04-G1 build, format, nine unit and FounderOnboards passed. Created company, selected tenant, saved hours and enrolled a technician through HTTP. Initial MFA identity synthetic.
- 2026-12-26 S10 · S10-T8 Angular build, three tests and Playwright verified both deltas ignore unrelated bins. SQL freeze drill passed. Existing sweep runs every 12 hours.
- 2026-12-26 S11 · S11-T3,T8,V2,V3 build, unit, targeted PostgreSQL and browser checks passed. Verified concurrent issue and refund reservations, immutable bills, signed duplicate and out-of-order notices. Manual taxable amounts, no automatic settlement.
- 2026-12-27 S12 · S12-T7 build, format, nine unit tests, three focused PostgreSQL cases and browser smoke passed. Confirmed disabled default, stable tie-break, duplicate assignment replay and interrupted delivery recovery. Provider and dispatcher review remain open.
- 2026-12-27 S13 · S13-T2,V1 format, build, nine unit tests, PostgreSQL TwoVisits, Angular tests and browser smoke passed. Mixed canceled, overdue, reopened and refunded work verified across six metrics. Finance sign-off pending.
- 2026-12-27 S14 · S14-T3,T6,T7,V1 Release build and 9 unit, 37 integration, 3 Angular tests passed. Browser, PITR, logical restore, incremental migration, format, full npm audit passed. Local list, booking and SignalR p95 292.1, 802.6 and 1329.5 ms. No production approval.
- 2026-12-27 S03 · S03-G1 GitHub Actions run 52060472690 on 9ab6d21 completed scripts/verify.sh successfully, including isolation.sh. Latest local 37-test suite passed.
- 2026-12-27 S15 · S15-V1 sh scripts/rehearse-rollback.sh 8baf260 passed locally only. Staging awaits D16 and approval.
- 2026-12-27 S03 · S03-T2 Release build, format, unit and seven isolated authentication and onboarding tests passed. Synthetic signed code flow with PKCE and logout. Entra registration and live MFA verification remain open.
- 2026-12-27 S14 · S14-T2 sh scripts/release-test.sh passed. Release smoke with SG_AXE_PATH passed all 14 scans. Manual review open.
- 2026-12-27 S15 · S15-G1 python scripts/progress.py --check and local document links passed. Reviewed all 29 open items. Release held.
- 2026-12-27 S11-T10 · python tests/reconcile.py passed 3 tests. Manual export comparison only. Provider retrieval and timeout checks pending.
- 2026-12-27 S12-V3 · Release build, format, 14 unit tests and 38 isolation tests plus synthetic email outage and both recovery drills passed. Booking p95 first missed at 1021.4 ms and reran at 825.9 ms. WhatsApp awaits D17.
- 2026-12-27 S14-T4 · dotnet format and sh scripts/release-test.sh passed. Local p95 list 420.3 ms, booking 817.3 ms, alerts 1259.9 ms. Deployed TLS and storage encryption unverified.
- 2026-12-27 UI redesign · Production Angular build, Prettier, three Angular tests, Release smoke with 14 axe scans and four role journeys passed. Reviewed 30 synthetic screens and sign-in widths from 320 to 1440 px. Manual accessibility sign-off remains open.
- 2026-12-27 UI controls · Angular port of shadcn/ui field, calendar, dialog and sheet patterns. Prettier, production build, five unit tests and Release smoke with 16 axe scans passed. Checked the calendar at 320 px. Manual screen-reader and cross-browser checks remain open.
- 2026-12-27 F00 · Checked public sources and verified the progress table.
- 2026-12-27 F01 · Angular production build, formatting, five unit tests and Release smoke with axe passed. Playwright checked multiple terms, owner, priority and reset.
- 2026-12-27 F02 · Release API build, tenant and role isolation test, generated client, Angular build, eight tests, formatting, Playwright and axe passed. Local nearest-neighbor suggestions are advisory.
- 2026-12-27 F03 · Angular build, eleven unit tests, formatting and Release browser smoke passed. Private notes excluded and activity focus verified.
- 2026-12-27 F04 · Release build, 14 backend and 13 Angular unit tests, 44 integration tests on rerun, 17 accessibility scans and worker replay passed. Initial list p95 miss recorded in release evidence.
- 2026-12-27 CI · Full Debug and Release verification passed locally. Default verification to Release and report failed stages and load timings in GitHub Actions. Hosted failure logs unavailable.
- 2026-12-29 F05 · Reviewed three public implementations and checked dispatch scope against Board.cs and CapacityRoutes.cs. Progress check passed.
- 2026-12-29 F06 · Search dispatch and compare booked workloads. Angular build, Prettier, npm test and sh scripts/smoke.sh with axe passed.
- 2026-12-29 F07 · Add a company-local agenda with daily totals and keyboard rescheduling. Angular build, Prettier, npm test and sh scripts/smoke.sh with axe passed.
- 2026-12-29 F08 · Compare fitting appointments and invalidate stale suggestions. Angular build, Prettier, npm test and sh scripts/smoke.sh with axe passed.
- 2026-12-29 F09 · Separate dispatch controls and verify narrow appointment layouts. Angular build, Prettier, npm test and sh scripts/smoke.sh with axe passed.
