# Pilot review packet

Synthetic samples for rehearsal only. Collect de-identified equivalents with consent outside Git. Remove contact details, tax identifiers, signatures and image metadata.

| Sample | Example | Review question |
|---|---|---|
| Job form | SG-1042, site 2, HVAC leak, high, manager callback 09:00 IST, two visits | Dispatcher, who accepts a missed callback and where is the last update recorded? |
| Shift | Tech A, Mon–Tue 09:00–17:00 IST, break 13:00–14:00, Central, HVAC | Technician, how do you report no access or a failed upload? |
| Invoice | INV-41, 75 min ₹600, valve ₹400, illustrative GST ₹180, paid ₹500, balance ₹680 | Accountant, what prevents rebilling the first visit? |

Walk through [exceptions](walkthrough.md) with pilot leads. Record reviewer, date, disputed permissions, corrections and explicit approval of the [matrix](role-matrix.md). Approval is outstanding.

## Operations pilot record

Copy this section into the approved private pilot workspace for each company. Leave unknowns blank. Keep personal information, company identifiers and live service credentials out of this repository.

### Entry checks

| Check | Evidence to retain privately | Reviewer and date |
|---|---|---|
| Field observations and sample documents | De-identified forms and changes agreed with dispatch, field staff and accounting | |
| Permissions and exceptions | Approved role matrix, decision log and person covering each escalation | |
| Access | Registered issuer, MFA check, company switch, revocation and sign-out | |
| Infrastructure | Approved hosting region, budget and retention, private storage, current scanner signatures, backup restoration and alert routing | |
| Customer communications | Approved sender, owner permission to send, consenting test recipient and verified receipt | |
| Source data | CSV dry-run and source-system reconciliation, corrections and approved import batch | |

### Rehearsal and training

1. Sign in with an administrator, set the timezone and service hours, and invite separate manager and technician identities. Set up two qualified technicians and their shifts. Confirm that a technician cannot open the customer directory.
2. Preview a small authorized file under **Import customers and sites**. Reconcile the total against ready, duplicate and invalid counts. Correct source rows and repeat. Apply only a fully ready batch. Previewing it again should list existing source mappings.
3. Have the manager log and triage one ticket at the correct site. Book and reassign a visit. Check the old technician loses access, the new technician sees the assignment, and no conflicting appointment was created.
4. Have the technician clock in, start travel, arrive, and request a follow-up with a reason and review date. Use free-text parts. Book a return visit on the same ticket. Interrupt a save, retry and check for one work log. Verify the evidence download from an authorized desk account.
5. Complete the return visit and have the manager review, resolve and close it. Check timestamps, history, private note visibility, the local time in the email and recipient confirmation. Record delivery failures separately from booking failures.
6. Rehearse a separate cancellation and an unavailable technician. Verify the booking is released only after cancellation or reassignment. Keep stock and accounting in the existing systems.

### Measurement

Collect four weeks of baseline data and four weeks of pilot data with the same company-local week endings. Use **Work queue → Pilot metrics**. For each week record the number of booked intake tickets, the median elapsed minutes to first booking, completed visits, visits documented on the finish date, and current unbooked backlog. Capture backlog at each week end. Historical date selection still shows today's backlog.

| Period | Week ending | Booked | Median minutes | Completed | Same day | Backlog | Sample reviewed |
|---|---|---|---|---|---|---|---|
| Baseline 1 | | | | | | | |
| Baseline 2 | | | | | | | |
| Baseline 3 | | | | | | | |
| Baseline 4 | | | | | | | |
| Pilot 1 | | | | | | | |
| Pilot 2 | | | | | | | |
| Pilot 3 | | | | | | | |
| Pilot 4 | | | | | | | |

Calculate the four-week median from individual ticket durations. Use total same-day visits divided by total completions. Report empty samples as unavailable. The proposed targets are a 20% reduction in median time and 90% same-day documentation. Review a fixed ticket sample and investigate discrepancies.

### Activation and stop conditions

Activate the first company only after entry checks. Review incidents daily before onboarding the second company. Record incident time, affected company, severity, containment, owner, fix and retest. Stop affected work on any cross-company exposure or overlapping confirmed booking and preserve evidence privately.

For each company retain the reviewer, date, build revision, scenario results, proof of customer receipt, daily incident log and unresolved issues. Obtain written owner confirmation for both companies and zero cross-company disclosures or overlaps before opening Step 10. A local test pass alone cannot satisfy either pilot gate.
