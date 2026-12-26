# Release evidence

**HOLD** for live rollout. Local rehearsal only. Generated companies and fixtures use disposable PostgreSQL with forced RLS. No live providers or pilot data.

## Reproduce

Run `sh scripts/verify.sh` from the repository root using docs/COMMANDS.md. Set SG_LIST_TIMING to a private writable file to retain the list latency in milliseconds. The isolation script applies all migrations in order to a new PostgreSQL container and uses runtime credentials for API access. Only the deliberate clock and ledger fault injections use the container owner. They run in a rolled-back transaction.

## Coverage and remaining risks

- xUnit exercises transitions, stale versions, booking contention, tax examples, payment and refund replay, month-end recurrence, role denial, and cross-company reports. The container harness uses Docker CLI. Browser tests use Playwright with synthetic API fixtures. Independent live identity, manager and accountant browser journeys, mobile assistive technology and full WCAG 2.2 AA review remain pending.
- Anonymous API and authentication requests are capped at 120 per IP per minute. Authenticated subjects receive 600 per issuer and subject per minute per instance. Liveness is exempt. Validate proxy configuration and shared limits in staging.
- The worker checks each enrolled company every minute. Route structured event 5101 to engineering. It flags missing forced row security, pending events older than ten minutes, frozen or invalid stock and refund mismatches against local reservations. Gateway statement reconciliation and external paging remain untested.
- NuGet including transitive packages and npm production dependencies reported zero known advisories. The full npm audit reported 13 moderate and five high findings in development tooling. A compatible lockfile-only fix did not clear them. Review tar and domutils and validate a coordinated Angular tooling upgrade before release. CI checks application dependencies and reports tooling findings separately.
- D16 and D19 remain open. No customer record deletion policy was applied. Preserve statutory records, holds, audit and settlement evidence. Require written retention and erasure rules, encryption and key recovery verification, an isolated point-in-time drill with a 15-minute loss budget and four-hour recovery target, and named approvers before rollout.
- The local load fixture uses ten synthetic companies with 10,000 tickets each, ten concurrent sessions per company under one administrator identity per company, and validates all returned tenant IDs. It measures in-process HTTP requests including deserialization against Docker PostgreSQL. The first run measured 9,526.1 ms p95. Follow-up changes index the priority order, evaluate membership once per statement and disable change tracking for lists. Distinct-user staging load, booking p95 below one second and live alerts under five seconds remain unverified.

## Local run on 2026-12-26

After tuning, the list burst measured **467.3 ms p95** against the 500 ms target. The pool was capped at 16 connections. This single result has limited headroom. All 32 integration tests passed. The synthetic stale-event and inventory discrepancy drills passed. Logical dump, restore into pilot_recovery and scoped runtime comparisons took **3 seconds** including the 100,000 synthetic tickets. This does not measure WAL recovery or production RPO. The standard verification also passed nine unit tests, three Angular tests and browser smoke.

## Step 15 release rehearsal

The Release build passed nine unit tests, 32 PostgreSQL integration tests and three Angular tests. A manager opened the AC leak at site two, booked both visits and verified the repair. The technician installed one reserved valve. One issued invoice included labour from both visits. The first ₹500 payment left ₹680 due. The list burst measured 476.5 ms p95. The logical backup, restore and checks took three seconds. The browser test initially timed out on a label locator. After switching to the accessible combobox role, the Release smoke suite passed including maintenance preview, report CSV download, OpenAPI comparison and worker replay. Formatting checks passed. No staging rollback or live rollout was attempted.
