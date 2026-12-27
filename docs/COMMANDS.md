# Development commands

Run from the repository root on Linux with Docker Compose v2, OpenSSL, .NET SDK 10.0.405, Node 24.22.3, npm 11.19.1 and Python 3.12. Use a Python virtual environment with Playwright 1.62.0 and Chromium.

```sh
python -m pip install playwright==1.62.0
python -m playwright install chromium
sh scripts/verify.sh
```

The verification script creates local credentials only when absent. It uses ports 55432 and 5082, leaves PostgreSQL running and stops the temporary API and workers. Use a fresh Compose project name and an unused DB_PORT to test an empty database. Keep the matching .env for an existing volume. Never use production credentials.

## Individual steps

```sh
test -f .env || sh scripts/init-env.sh
chmod 644 db/init.sql
docker compose up -d --wait
sh scripts/check-db.sh
sh scripts/migrate.sh
dotnet restore --locked-mode
dotnet build --no-restore -m:3
dotnet format whitespace --verify-no-changes --no-restore
dotnet test tests/Unit --no-build
(cd web && npm ci && npm run build && npm test -- --watch=false)
sh scripts/smoke.sh
```

To serve the built Angular app and API together, run the following in one terminal.

```sh
. scripts/local-env.sh
dotnet src/Api/bin/Debug/net10.0/Api.dll --urls http://127.0.0.1:5082 --webroot "$PWD/web/dist/web/browser"
```

In another terminal verify liveness and start the worker.

```sh
curl -fsS http://127.0.0.1:5082/health/live
python tests/api.py
python tests/browser.py
. scripts/local-env.sh
dotnet src/Worker/bin/Debug/net10.0/Worker.dll
```

With the development API running, regenerate the contract and Angular client using `sh scripts/client.sh`. Review the diff and rebuild the frontend. Stop foreground processes with Ctrl+C and stop PostgreSQL with `docker compose stop`.

The current outbox accepts system probes only. The SQL bootstrap runs on first initialization. The migration runs under sg_migrate. The worker only receives sg_runtime through the connection string. Staging is pending approval and infrastructure decisions.

## Current cloud workspace

The locally installed SDK lives outside Git. For sandboxed shells with read-only home directories, use the following before running the commands above on this machine.

```sh
export PATH="/workspace/sdk:$PATH"
export HOME=/workspace/cache DOTNET_CLI_HOME=/workspace/cache
export NUGET_PACKAGES=/workspace/cache/packages npm_config_cache=/workspace/cache/npm
export XDG_DATA_HOME=/workspace/cache/data TMPDIR=/workspace/cache/tmp
mkdir -p "$TMPDIR"
```

## Estimate review

The original 18-week plan still assumes parallel engineering and shared QA and infrastructure support. Local scaffolding verifies the toolchain. It provides no estimate for provider approval or field validation. Reassess delivery dates after staging smoke tests and pilot lead review. Keep inventory and finance behind the pilot gate.

## Identity and membership checks

Run `sh scripts/isolation.sh` after the build and database setup. A separate PostgreSQL container receives synthetic data during migration. All application checks connect as sg_runtime. The test host generates authenticated cookies internally. No test authentication endpoint is installed.

For real sign-in register the HTTPS callback /signin-oidc with Entra External ID. Supply Oidc__Authority (tenant-specific HTTPS issuer), Oidc__ClientId and Oidc__ClientSecret through protected runtime settings. Use HTTPS for /auth/login. Without registration login returns 503. Provision matching issuer and subject memberships separately. Confirm the provider emits validated MFA evidence before enabling privileged access.

## Company administration

On HTTPS, sign in with MFA and choose Create company. Supply the legal and display names. The new administrator can set the timezone, weekly hours (one HH:mm-HH:mm interval per open day), holiday dates, support email, accent and a PNG up to 128 KB. Logo bytes stay in private PostgreSQL settings. The email and invoice examples are previews only.

Use the exact subject from the same OIDC issuer and application for invitations. Share the company and invitation IDs privately. The recipient signs in with MFA and chooses Join by invitation within 48 hours. No email is dispatched automatically. Staff rows currently use membership IDs. Administrative operations recheck the active role and reject stale versions. Live connection termination remains pending.

The browser switch test uses Playwright route fixtures. The integration suite independently uses disposable PostgreSQL and test-host session cookies. A registered provider is needed to verify interactive onboarding end to end.

## Customer and ticket desk

Choose an active company as an administrator or manager with MFA. An administrator must save business hours before the first request. The desk uses the company timezone and skips closed days and holidays. Override the example minute targets using configuration such as `DeskTargets__High__Response` and `DeskTargets__High__Resolution`. Changes affect future tickets only.

1. Add a customer and a named site. Include a matching phone or email for the preferred channel. Confirm shared household details only after checking the warning.
2. Search by name, phone, email or a reference such as SG-00001. Choose the site and log the issue. The server records the site address, calendar and deadlines at intake.
3. Choose Triage and record the required skills. Use Private note for internal details. Record sent reply logs an existing communication. It sends no message. A connected call or recorded reply stops the first-response clock.
4. The queue shows up to 100 open tickets ordered by the next deadline. Search returns up to 50 customers. The API supports older ticket activity through the exclusive `before` position cursor.

The desk currently stops at triage or cancellation. Waiting and post-visit transitions, attachments and external communication delivery are pending. Playwright uses synthetic responses for the signed-in desk. The separate integration tests use the API and a disposable database with runtime credentials.

## Technician capacity and attendance

Invite and activate a technician, then open Profiles, shifts and leave as a manager or administrator. Save a name, comma-separated areas, skill grants and weekly shifts before recording approved leave. Breaks use local 24-hour times, for example `12:00-12:30, 15:00-15:15`. An earlier end rolls into the following day. Save the profile before approving leave.

Use Check availability for an inclusive range of up to 31 calendar days. The API returns dated UTC intervals and the screen shows company-local times. Skill validity includes the entire expiry date. These are capacity windows before booking constraints. Reviewing attendance is a separate step.

Technicians see their own punches. Clock in during a shift outside breaks, holidays and approved leave. Clock out once, even if the shift has ended. Managers can review open sessions, missed shifts and timestamp corrections under Attendance records. Corrections require actual times and a reason. The review lists missing starts from the previous seven days through today, up to 200 session records with open sessions first, and the 200 most recent edits. Scheduled hours are never copied into attendance automatically.

## Dispatch board

With a manager or administrator membership and MFA, triage a ticket and enter required skills separated by commas. Configure the technician's profile, service areas, shifts and skill expiry before booking. The board lists work awaiting dispatch separately from the ticket owner queue.

Choose a date and Day or Week. Select an unassigned request with Enter or drag it onto a technician's day. Enter the service area and choose Find alternatives. Each option starts at the first available minute of a window. The ranking uses the earliest opening, then booked minutes that local day, then employee ID. Adjust the local start time if needed and confirm. Select an existing visit to move or reassign it. Dragging alone never commits a booking.

A 409 leaves the form intact and requests fresh openings. A 412 requires selecting the refreshed record. Save uses the ticket version, the visit version for moves, and an idempotency key. An identical retry returns the original confirmation. Configure the trailing travel allowance with `Scheduling__BufferMinutes` (0–240, default 0). Existing visits keep their stored buffer until moved.

Approved leave and revoked technician access mark affected bookings for reassignment. Manager alerts include visits outside the current day or week. The board refreshes every minute while visible and idle. Use Refresh board for immediate review. Resolve an alert by moving the visit. The previous slot stays reserved until a successful move.

PostgreSQL needs the btree_gist extension. Local Docker setup installs it before migrations. On managed databases ask the database administrator to enable it before applying migration 014. Use `sh scripts/verify.sh` for the full suite. The isolation test runner creates a disposable PostgreSQL instance. Calendar interaction tests use Playwright fixtures, while booking races use real transactions.

## Local pilot rehearsal

Use synthetic data only. Run the following commands before an operational review.

```sh
dotnet build -c Release
dotnet test tests/Unit --no-build -c Release
CONFIGURATION=Release sh scripts/isolation.sh
```

The last command runs the booking races and worker restart checks in an ephemeral PostgreSQL container. It backs up the synthetic database and restores it into a separate empty database in that container. It compares scoped reads as sg_runtime and rejects unscoped access. The database administrator is used only for database maintenance. The container is removed on exit.

For the development Compose instance run `sh scripts/monitor.sh` while the API is running. Set API_ORIGIN if necessary. Check API health, dead events, overdue queues and mail failures. Investigate Unknown delivery outcomes with the provider before resending. A nonzero pending count is expected without worker enrollment.

Pause writes and cleanup for a consistent volume snapshot. Set Evidence__Root to the private photo volume if configured. Run `sh scripts/backup.sh /absolute/new/protected/directory` on an encrypted disk outside the checkout. Treat a missing SHA256SUMS file as an incomplete backup. Verify with `sha256sum -c SHA256SUMS` inside the directory. Rehearse restoring both stores in an isolated network with outbound delivery disabled. Provision matching roles and the btree_gist extension, restore the dump with pg_restore into an empty database, extract the photo archive to a new private volume, and verify tenant access and file counts before switching any connections.

Before real use, configure managed alerts, backup schedules, retention and off-host encrypted storage. Record recovery times and verify linked photo recovery in the target environment. These local checks do not approve pilot activation.

For a desk photo, the authenticated client first requests `GET /api/v1/evidence/{id}/grant`. It sends the returned token as the `X-Evidence-Grant` header on the photo request. Grants expire in two minutes and are bound to the selected company, staff member and photo. Each request rechecks membership. Keep tokens out of URLs, logs and persistent storage. Replicas must share a protected ASP.NET Core Data Protection key ring.

## Warehouse rehearsal

Inventory is off by default. Set Inventory__<company UUID>__Enabled in the API and worker for a synthetic rehearsal. Enroll the same UUID in the worker tenant list. The company sweep checks ledger totals on startup and every twelve hours. Investigate frozen bins against physical counts. Never edit balances. The separate CountVerified flag under the company key gates technician installations. Only set it for real users after signed count reconciliation. Use the warehouse panel to create a SKU in each warehouse, receive opening quantities, reserve against the queue and review movements. A technician on site can load allocated parts. The pilot free-text field has no stock effect.

## Maintenance and reports

Enroll companies through Worker__Tenants__0 and subsequent indices for the minute-by-minute deadline scan. Managers can refresh the maintenance panel, select a customer and intake site, enter an anchored monthly plan and inspect the next three outstanding dates. Run each active plan daily and after downtime. Repeat for backlogs over 30 dates. Jobs start unassigned with normal priority, blank skills and a 60-minute estimate. Verify the actual skill and duration requirements before dispatch. Pause suppresses creation until resumed. Generation is manual. The maintenance panel flags unassigned jobs. After triage, preview an area to rank eligible openings by earliest time, booked minutes that day and technician ID. An overdue plan uses today. Only after dispatcher approval may operations set Automation__<company UUID>__DispatcherApproved=true. This exposes a dispatcher-initiated action that recomputes the best opening, checks the ticket version and retries an overlap once. Otherwise use the manual board. No company is enabled by default.

Use Company reports for completion, first-visit outcomes, completed visits, SLA deadlines and authorized finance metrics. Dates are inclusive in the company time zone. Drill down through Source records. Download rechecks membership and reuses the displayed cutoff. The visits and first-visit endpoints also accept a technician UUID in the technician query parameter. The CSV contains numeric contributions per record. Exclude canceled rows from the completion denominator.

## Release rehearsal

Run `sh scripts/release-test.sh` from a disposable checkout with local credentials. This uses Release binaries and a production Angular build. The local API uses the Development environment for OpenAPI comparison. See [release evidence](release-evidence.md) and the [rollout runbook](rollout.md). No command in this rehearsal promotes a build.

## Daily settlement review

Finance should obtain independent, complete exports of the provider statement and corresponding gateway ledger entries for the same company, account and company-local day. Keep both outside Git. Exclude manual cash, credits and pending reservations. Normalize both files to this exact CSV header.

```csv
company,account,day,kind,reference,amount_paise,currency
00000000-0000-0000-0000-000000000001,acct_a,2026-01-01,Payment,pay_example,106200,INR
```

Use the provider entity ID once per final outcome. Map captured payments to Payment, processed refunds to Refund and failed refunds to Failed. Use positive integer paise for each. Run from the repository root.

```sh
python scripts/reconcile.py "$COMPANY_UUID" "$ACCOUNT" "$DAY" "$STATEMENT_CSV" "$LEDGER_CSV"
```

Exit 0 means the supplied entries agree. Exit 1 lists exceptions by source line number. Exit 2 requires correcting input or independently confirming no activity. Check statement completeness and investigate missing entries, amount differences and cutoff timing with Finance. Never post or retry based on this comparison. Status lookup after timeout and automated provider retrieval remain pending.

## Transport requirements outside Development

Serve HTTPS through to the API, including probes and SignalR. The API rejects cleartext requests with 400 before processing user input. It does not trust a client-supplied forwarded protocol header. For a gateway, configure TLS to the backend with a verified certificate. Keep Development off deployed services.

Both API and worker require PostgreSQL connection strings with `SSL Mode=VerifyFull`. Use a hostname matching the database certificate and install the issuing CA in the runtime trust store or specify a trusted root certificate file. Keep `Log Parameters` and `Include Error Detail` off. Use protected settings for credentials.

In approved staging, verify rejection of an untrusted certificate and a wrong hostname. Verify backups, evidence storage, database volumes and persistent application keys have encryption at rest, restricted access and tested recovery. Preserve evidence privately. Startup validation alone cannot confirm deployed encryption.
