# Step 15: Rollout and support


Weeks: 18


Goal: Controlled release with a way back.


Requires: Step 14


## Tasks

- [ ] **S15-T1** Runbook: backup, backward-compatible migrations, deploy API and worker, then Angular.
- [ ] **S15-T2** Smoke tests with synthetic accounts.
- [ ] **S15-T3** Failure plan: disable feature, pause workers, roll back app; keep invoices and settlement logs; reconcile before replay.
- [ ] **S15-T4** Ownership: engineering (alerts, workers), finance (discrepancies), support (communication, timeline).
- [ ] **S15-T5** [HUMAN] Enable one approved company; review a full business day; then expand.

## Required tests

- [ ] **S15-V1** Rollback rehearsed in staging.
- [ ] **S15-V2** Full AC-leak scenario passes on the release build.

## Exit gate

- [ ] **S15-G1** [HUMAN] Critical tests pass and pilot owners sign off.

## Do not

- Deploy without owner approval.
