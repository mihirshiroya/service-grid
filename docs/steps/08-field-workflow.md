# Step 08: Mobile field workflow and pilot notifications


Weeks: 8


Goal: Technicians complete work and people are informed.


Requires: Step 7; D10, D12, D15


## Tasks

- [x] **S08-T1** Mobile agenda GET /me/visits with address, contact, issue, parts, instructions.
- [x] **S08-T2** Visit transitions with timestamps; follow-up sets ticket to Waiting; final completion proposes resolution.
- [x] **S08-T3** Work summary, labour minutes, parts (per D10), photos; reason for no access or missing sign-off.
- [x] **S08-T4** Attendance punches from mobile (POST /attendance/punches).
- [ ] **S08-T5** Evidence upload: size/type limits, malware scan before release, orphan cleanup.
- [x] **S08-T6** Flaky network: keep the form, show unsent state, retry safely; never claim success before server confirms.
- [x] **S08-T7** Outbox worker: leases, backoff, dead-letter for permanent failures.
- [x] **S08-T8** SignalR in-app inbox; reconnect fetches missed items by cursor.
- [ ] **S08-T9** Customer email on book, reschedule, cancel with local window and company contact; recheck booking version before send.
- [ ] **S08-T10** Delivery history per event, recipient and channel; manual retry that leaves the booking intact.

## Required tests

- [x] **S08-V1** Retried completion records one work log.
- [ ] **S08-V2** Worker restart loses no event and does not resend delivered ones where the provider allows deduplication.
- [ ] **S08-V3** Cancelled booking suppresses stale messages.
- [x] **S08-V4** Playwright phone viewport with interrupted connection.

## Exit gate

- [ ] **S08-G1** The two-visit scenario (without stock or billing) passes end to end.

## Do not

- Build offline sync.
- Build WhatsApp.
