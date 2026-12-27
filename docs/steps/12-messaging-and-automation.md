# Step 12: WhatsApp, SLA alerts and recurring work


Weeks: 15


Goal: Automation runs once and can be trusted.


Requires: Step 11; D11, D17


## Tasks

- [ ] **S12-T1** Company sender registration, approved templates with allowed fields and preview.
- [ ] **S12-T2** Channel preference and recorded WhatsApp opt-in rechecked at send; permitted email fallback or staff follow-up.
- [ ] **S12-T3** Delivery callbacks and history.
- [x] **S12-T4** SLA warning at 80% and escalation at breach, once per ticket per target.
- [x] **S12-T5** Maintenance plans: start, frequency, lead days, end; preview next three dates; month-end clamp keeping anchor; pause.
- [x] **S12-T6** Unique occurrence per plan and local due date; catch-up after outage.
- [x] **S12-T7** Optional auto-booking with ranking, stable tie-break, conflict retry; otherwise leave unassigned and alert.
- [ ] **S12-T8** Preview mode against pilot data; review suggestions with dispatchers.

## Required tests

- [x] **S12-V1** Daily run twice creates one job.
- [x] **S12-V2** 31st-of-month anchor across February.
- [ ] **S12-V3** Provider outage and worker restart: no duplicates or stale reminders.

## Exit gate

- [ ] **S12-G1** [HUMAN] Dispatchers approve previewed assignments before auto-booking is enabled.

## Do not

- Send without consent.
- Send real messages from test environments.
