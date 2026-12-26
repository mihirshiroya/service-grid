# Step 06: Technician capacity and attendance


Weeks: 6


Goal: The system knows who can work when, and why not.


Requires: Step 5


## Tasks

- [x] **S06-T1** Skills with optional expiry; service areas.
- [x] **S06-T2** Weekly shifts, breaks and approved leave, expanded into dated windows.
- [x] **S06-T3** Clock in/out once per shift; at most one open session per employee.
- [x] **S06-T4** Missing punch flags and manager correction with reason and audit; attendance never rewrites hours silently.
- [x] **S06-T5** GET /availability by skill, area, duration and date range, with a reason for each excluded technician.
- [x] **S06-T6** Angular staff profile, shift editor, leave approval and attendance screens.

## Required tests

- [x] **S06-V1** Overnight shifts, skill expiry, holidays, breaks, missing clock-out.

## Exit gate

- [x] **S06-G1** Availability explains every exclusion and a manager can correct attendance traceably.

## Do not

- Calculate payroll.
