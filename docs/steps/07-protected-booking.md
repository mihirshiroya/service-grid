# Step 07: Dispatch board and protected booking


Weeks: 7


Goal: Double booking is impossible.


Requires: Step 6; D09


## Tasks

- [x] **S07-T1** Visit entity with technician, start, end, stored buffered range, status and version.
- [x] **S07-T2** Enable btree_gist; GiST exclusion constraint on (tenant_id =, technician_id =, buffered tstzrange &&) for active statuses only, half-open.
- [x] **S07-T3** Lock the technician row so leave changes and bookings serialize.
- [x] **S07-T4** POST /tickets/{id}/visits with technicianId, startsAt, endsAt, ticketVersion and Idempotency-Key; store request hash and response per company, actor, operation; changed payload is rejected.
- [x] **S07-T5** Commit visit, ticket status, audit and outbox together; 201 on success, 409 conflict, 412 stale.
- [x] **S07-T6** PATCH /visits/{id} reschedule and reassign; failure keeps the old slot.
- [ ] **S07-T7** Day and week calendars with unassigned queue; eligibility filters and ranking.
- [ ] **S07-T8** Keyboard-accessible booking form as well as drag and drop; on 409 keep input and refresh alternatives.
- [ ] **S07-T9** Flag visits affected by leave or membership revocation into a reassignment queue with manager alert.

## Required tests

- [x] **S07-V1** Parallel requests on real PostgreSQL: one booking, one 409.
- [x] **S07-V2** Adjacent bookings pass with zero buffer and fail when buffers overlap.
- [x] **S07-V3** Identical retry returns the original result.
- [x] **S07-V4** Reassigned technician loses job access immediately.

## Exit gate

- [ ] **S07-G1** All concurrency tests pass repeatedly (run at least 20 times).

## Do not

- Check overlap only in C#.
- Use the in-memory EF provider for these tests.
