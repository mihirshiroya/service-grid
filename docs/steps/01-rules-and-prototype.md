# Step 01: Confirm rules and prototype


Weeks: 1


Goal: Agree behaviour before building.


Requires: Nothing


## Tasks

- [ ] **S01-T1** [HUMAN] Shadow a dispatcher, technician and accountant; collect anonymized job forms, shift calendars and invoices.
- [ ] **S01-T2** [HUMAN] Answer D01–D13 in docs/DECISIONS.md; start provider registrations.
  - D01–D13 approved. Provider registrations remain unconfirmed.
- [x] **S01-T3** Write docs/role-matrix.md: every action against every role.
- [x] **S01-T4** Write docs/state-transitions.md: from, to, who, preconditions and side effects for tickets and visits.
- [x] **S01-T5** Build a clickable prototype in prototype/ (ticket, calendar, phone agenda) with fake data; it is throwaway code.

## Required tests

- [x] **S01-V1** Walk the two-visit scenario through the prototype and list every exception with its owner.

## Exit gate

- [ ] **S01-G1** [HUMAN] Pilot leads can say who handles every exception and approve the role matrix.

## Do not

- Start the production backend.
- Treat a proposed default as approved.
