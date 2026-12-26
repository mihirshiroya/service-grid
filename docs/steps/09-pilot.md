# Step 09: Operations pilot


Weeks: 9–10 (baseline through 12)


Goal: Two real companies use it safely.


Requires: Step 8

Use the [pilot record](../pilot-review.md#operations-pilot-record) for each company. Keep actual data and approvals in a private workspace.


## Tasks

- [x] **S09-T1** CSV import with source ID mapping, row validation, duplicate report, reconciliation counts and dry run.
- [x] **S09-T2** Monitoring, backups and a tested restore before any real data.
- [ ] **S09-T3** [HUMAN] Record four weeks of baseline data; agree retention basics.
- [ ] **S09-T4** [HUMAN] Train users; activate company 1, review incidents daily, then company 2.
- [x] **S09-T5** Instrument: median intake-to-first-booking time; same-day documentation rate; sample sizes and unbooked backlog.

## Required tests

- [x] **S09-V1** Import dry run reconciles for each company.
- [x] **S09-V2** Isolation and booking suites pass on the release build.

## Exit gate

- [ ] **S09-G1** [HUMAN] Both companies completed intake, reassignment, return visit, completion and email delivery.
- [ ] **S09-G2** [HUMAN] Zero cross-company disclosures and overlapping bookings; blocking issues fixed; owner signs off.

## Do not

- STOP: no inventory or finance writes until this gate is ticked.
- Replace the pilot companies' accounting or stock processes.
