# Step 14: Security, performance and recovery


Weeks: 17


Goal: Evidence that it is safe to release.


Requires: Step 13; D16, D19


## Tasks

- [ ] **S14-T1** Coverage review: xUnit for states, tax, recurrence; Testcontainers for security, migrations, contention; Playwright for each role and mobile.
- [ ] **S14-T2** WCAG 2.2 AA check: keyboard, focus, contrast, errors.
- [ ] **S14-T3** Load test: 10 companies x 10,000 tickets, 100 users; p95 list < 500 ms, booking < 1 s, live alerts < 5 s.
- [ ] **S14-T4** Encryption in transit and at rest, log redaction, dependency scanning, rate limits, access revocation.
- [ ] **S14-T5** Retention and deletion rules, including financial record exceptions.
- [ ] **S14-T6** Point-in-time restore into an isolated environment; targets 15 min data loss, 4 h recovery.
- [ ] **S14-T7** Alerts: isolation failure, settlement mismatch, negative stock, pending event older than 10 minutes.

## Required tests

- [ ] **S14-V1** All critical suites pass.
- [ ] **S14-V2** Restore rehearsal timed and recorded.

## Exit gate

- [ ] **S14-G1** No open critical defect; results recorded in docs/release-evidence.md.

## Do not

- Raise thresholds or skip tests to pass.
