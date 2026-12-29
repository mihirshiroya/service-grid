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

## 2026-12-27 local readiness checks

The Step 14 load fixture now signs in 100 distinct manager identities across ten companies, each holding 10,000 tickets. Each manager lists 100 records and books an eligible technician for a different date. Tests verify tenant IDs and booking results. The alert clock starts at the beginning of the booking burst. The test drains the transactional outbox through the same claim and publish functions used by the worker, then reads all 100 expected event positions through authenticated SignalR streams. This exercises in-process API and PostgreSQL latency. Independent worker polling, internet latency and staging capacity remain unmeasured.

A first local run measured 512.7 ms list, 2,109 ms booking and 2,658.7 ms notification p95. Under load the planner scanned and sorted 10,000 tickets for a 100-row page while table statistics were stale. In the disposable database the faster statistics refresh selected the queue index. The API now waits for each company's write turn before taking a pooled connection. The database transaction lock remains authoritative across replicas. Booking reads the selected technician and overlapping leave only.

The dependency upgrade uses Angular 22, TypeScript 6 and Node 24.22.3. A fresh npm install from the lockfile, production build, Angular tests, Playwright smoke and full npm audit passed. The audit reported zero findings including build tooling. Browser checks include administrator and technician journeys, manager keyboard navigation and focus, accountant billing access, mobile layout and denied menu checks. The application still needs a manual WCAG 2.2 AA audit and screen-reader testing.

The worker reports unmatched signed provider notices after one day and mismatched settlement amounts immediately at its next scan. Reconcile exact entity references in paise. The detector does not fetch missing events from provider statements. Route operational alarms to the on-call team before staging.

The recovery rehearsal runs only in a disposable PostgreSQL container. It streams a physical base backup, archives WAL, inserts a marker before a named recovery point and a second marker after it. A second cluster with TCP disabled must recover only the first marker, deny unscoped access and return the correct scoped data. Test archives share disposable storage. Live backup storage, encryption, isolation of failure domains and production recovery objectives need independent verification.

The final local Release isolation run passed 37 tests. The combined p95 measurements were **292.1 ms list**, **802.6 ms booking** and **1,329.5 ms alert**. Targets remained 500 ms, 1,000 ms and 5,000 ms respectively. Results varied with host load in earlier runs. The physical recovery test recorded one second of WAL archive wait and one second for replay and scoped checks after the base backup. The separate logical restore took three seconds. No production recovery claim is made.

Local rollback drill, predecessor 8baf260 against schema 039. Four integration tests passed, the old worker recovered an expired claim once and logical restore passed. No staging traffic or infrastructure was exercised. S15-V1 stays open.

## Authentication and accessibility regression checks

On 36d27ca the Release rehearsal passed 9 unit, 38 PostgreSQL integration and 3 Angular tests plus browser smoke, worker and recovery checks. List, booking and alert p95 were 302.1, 936.7 and 1420.7 ms. A signed local OIDC fixture exercised PKCE, nonce, issuer retention, MFA-backed company creation, CSRF and logout. Live Entra behavior remains unverified.

Playwright verified alert semantics for booking conflicts and unconfirmed field updates. The optional axe-core 4.10.3 scan reported no automated WCAG A or AA violations in 14 states across sign-in, administration, technician mobile, management and accounting. To repeat after the Release build, use an isolated tool directory and the synthetic local smoke environment.

```sh
tools_dir=$(mktemp -d)
npm install --prefix "$tools_dir" --ignore-scripts --no-audit axe-core@4.10.3
SG_AXE_PATH="$tools_dir/node_modules/axe-core/axe.min.js" CONFIGURATION=Release sh scripts/smoke.sh
```

Before accessibility sign-off, manually traverse each workflow in both directions without a pointer, check unobscured focus, zoom and reflow, and confirm error recovery and status announcements with a screen reader. Automated checks cannot establish full conformance.

## Transport and delivery follow-up

Staging-mode in-memory HTTP tests reject cleartext even with a spoofed forwarded protocol, verify HSTS on a non-local host, and check cache, referrer and content-type headers on a denied workspace request. Startup tests reject permissive PostgreSQL modes and sensitive error or parameter settings. These tests exercise configuration only. Actual certificate chains, gateway routing, deployed log sinks and encryption at rest still require D16 and staging verification.

The email drill verifies polling of the original operation after a lost submission, staff follow-up after a channel change and suppression after the service window. Malformed poll bodies remain pending. This does not verify WhatsApp callbacks, sender registration or real delivery.

## Field service enhancements

The Release build passed 14 .NET and 13 Angular unit tests. The first 100-user run measured list p95 546.8 ms against 500 ms, booking 916.7 ms and alerts 1414.3 ms. An isolated rerun of the same Release binaries passed 44 integration tests including site history, company isolation, role denial and the unchanged performance limits. The rerun measured 411.7 ms list, 792.7 ms booking and 1355.0 ms alerts. Both recovery drills passed. The variation leaves a capacity risk to check on dedicated staging hardware. No pilot throughput or staff time savings have been measured.

### Dispatch planning, 2026-12-29

The new planner uses the existing dispatch and availability responses. No server, database or threshold changes were made. [F06](https://github.com/mihirshiroya/service-grid/actions/runs/52485409403), [F07](https://github.com/mihirshiroya/service-grid/actions/runs/52485718009) and [F08](https://github.com/mihirshiroya/service-grid/actions/runs/52486109052) passed hosted verification. The [research-only run](https://github.com/mihirshiroya/service-grid/actions/runs/52484941397) missed the booking budget at 1,001.2 ms.

Two local Release runs of the same 100-session test on F08 passed 43 of 44 integration tests each. The load test failed both times.

| p95 in ms | List | Booking | Alert |
|---|---:|---:|---:|
| Target below | 500 | 1,000 | 5,000 |
| Local 1 | 1,091.9 | 2,755.9 | 4,232.0 |
| Local 2 | 1,224.1 | 1,996.3 | 3,255.1 |

Performance remains unresolved across environments. Profile the list and booking paths under representative pilot load before rollout. The local script stopped at the load failure, so recovery evidence for these changes comes from hosted verification. Browser journeys use synthetic API responses. They verify the user interaction and request payloads separately from PostgreSQL integration tests.
