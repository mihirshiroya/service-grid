# Step 05: Customers, sites and ticket intake


Weeks: 4–5


Goal: Managers can log, find and triage a request.


Requires: Step 4; D06–D08, D11, D13


## Tasks

- [x] **S05-T1** Customer with contact, channel preferences, billing address and multiple named sites; one contact method required, and a site before dispatch.
- [ ] **S05-T2** Search by name, normalized phone, email or ticket number (GET /customers?query=).
- [ ] **S05-T3** Duplicate contact warning with confirm; archive only when no active work.
- [ ] **S05-T4** Ticket: channel, site, issue, category, priority, skills, duration, owner, photos; per-company reference safe under concurrency.
- [ ] **S05-T5** Snapshot the booked site address on the ticket/visit.
- [ ] **S05-T6** Ticket state machine exactly as in DOMAIN_RULES.md (POST /tickets/{id}/transitions, returns permitted actions and version).
- [ ] **S05-T7** Priority policies and business-minute deadline calculation; snapshot on creation.
- [ ] **S05-T8** Timeline with cursor paging and role filtering; private notes separate from customer replies; call logs.
- [ ] **S05-T9** Queues: unassigned, due soon, overdue (oldest deadline first), waiting.
- [ ] **S05-T10** Angular: customer search, ticket form, queue, detail drawer, private notes, reply form.
- [ ] **S05-T11** Photo upload through scoped grants with type and size limits and tenant ownership checks.

## Required tests

- [ ] **S05-V1** Double submission returns one reference.
- [ ] **S05-V2** Unauthorized transitions are rejected.
- [ ] **S05-V3** Friday 16:30 + 2h = Monday 10:30, plus holiday cases.
- [ ] **S05-V4** Editing a site never changes an existing booked address.
- [ ] **S05-V5** Private notes never appear in any customer output.
- [ ] **S05-V6** Reopen keeps deadlines and history.

## Exit gate

- [ ] **S05-G1** A manager can log, find and triage a request without database help.

## Do not

- Build booking yet.
- Allow arbitrary status updates through PATCH.
