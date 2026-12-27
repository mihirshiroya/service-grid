# ServiceGrid rollout and recovery

Status is HOLD. Require the release evidence, named on-call contacts and written owner approvals before any live change. Start with one authorized company only. Store the change ID, company UUID, UTC window, build SHA, previous artifact digests, approvers and rollback owner in the restricted release log.

## Before the window

1. Engineering verifies the signed-off region, restore retention, encryption, managed secrets, registered sign-in redirect, MFA, persistent data-protection keys, private evidence storage and scanner. Check worker company allowlist against the pilot. Keep payment, mail and automatic booking off. Confirm the physical stock count and finance rules separately before enabling those functions.
2. Build immutable artifacts from the reviewed commit. Run `sh scripts/verify.sh` and `sh scripts/release-test.sh` in an isolated checkout with synthetic credentials. Test the previous API and worker against the upgraded schema in staging. Block deployment if either fails.
3. Capture an encrypted database backup and evidence snapshot, record their recovery points and verify restoration into an isolated network with outbound delivery disabled. Compare scoped reads, issued document numbers, settlement references, ledger balances and outstanding claims. Require a recoverable point within 15 minutes and timed recovery under four hours.

## Change window

1. Drain writes and pause workers. Apply only reviewed, additive migrations in order as the migration role, recording each filename in schema_history in the same transaction. Check forced row security, grants and the previous version smoke suite. Defer destructive cleanup to a separate change after the rollback window.
2. Canary the API with runtime credentials. Check /health/live, /api/status and authenticated access. Roll out workers with the same database and evidence root. Inspect claim age, failed events and alarm 5101. Publish Angular assets last, retaining previous hashed bundles. Check service-worker update and reload behavior.
3. In staging use two synthetic companies. Confirm company switching clears data, direct cross-company downloads fail, and a technician cannot open finance reports. Run the AC leak workflow, check one invoice for two visits, partial and final payments, credit, refund and both CSVs. Verify outbox replay produces one notification. Never use a real recipient or payment instrument.
4. With approval, enable only the pilot company. Support records the timeline, impact, customer reports and communication approvals. Engineering monitors errors, tenant denials, alert lag, worker leases, backlog and stock. Finance reconciles issued taxable value, credits, receipts, refunds and gateway statements separately. Review a full business day with pilot owners before a separate expansion decision.

## Stop and recover

On suspected isolation failure, settlement discrepancy, negative stock, stale outbox or failed smoke, stop expansion immediately. Restrict affected access and writes. Engineering pauses worker replicas and delivery, disables inventory and removes affected company enrollment. Preserve the logs, operation IDs, evidence, audit history and database. Roll Angular, API and workers back to recorded compatible artifacts with workers still paused. Keep additive schema changes. Never delete invoices, renumber documents, truncate queues or restore over live transactions.

Finance compares every uncertain reference with provider records and flags unknowns for manual review. Engineering reconciles reservations, visits, attachment links and event leases against the database. Replay only confirmed missing operations with original idempotency keys after approval. Restore into a separate environment for data loss, reconcile the intervening period and obtain explicit cutover approval. Rerun smoke and isolation checks, restart one worker and verify lag falls before resuming writes. Support records UTC milestones, affected scope, resolution and the next approved update. Record post-incident actions and owners.

Run `sh scripts/rehearse-rollback.sh <reviewed-ancestor-sha>` locally with Docker and the pinned SDK. It builds the previous application in a temporary directory and runs it against a fresh database with current migrations, then checks recovery. Review and remove the printed temporary directory after inspection. Staging still requires a deployment and rollback with approved infrastructure.
