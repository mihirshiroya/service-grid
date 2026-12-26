# Step 11: GST invoicing, payments and refunds


Weeks: 13–14


Goal: One correct invoice per job and reconciled money.


Requires: Step 10; D02, D17, D18


## Tasks

- [ ] **S11-T1** [HUMAN] Tax adviser supplies approved examples and rules (D18).
- [x] **S11-T2** Effective-dated tax rules using decimal; block unsupported treatment.
- [x] **S11-T3** Billing queue; drafts importing approved labour and parts across visits; documented adjustments; unique source links.
- [x] **S11-T4** POST /invoices/{id}/issue: locked sequence per company, financial year and series; immutable snapshot.
- [ ] **S11-T5** PDF rendered from snapshot, stored privately; secure link emailed to billing contact.
- [x] **S11-T6** Credit notes linked to invoices.
- [x] **S11-T7** Manual payments and allocation; reject excess; statuses unpaid, partial, paid, overdue.
- [x] **S11-T8** Gateway: verify signature on raw body, resolve company from provider account, deduplicate by account + event ID.
- [x] **S11-T9** Refunds with reservation, cap, approver, provider reference and outcome; failure releases hold.
- [ ] **S11-T10** On timeout query provider status before retry; daily reconciliation.

## Required tests

- [x] **S11-V1** INR example from DOMAIN_RULES.md, local and interstate.
- [x] **S11-V2** Duplicate and out-of-order callbacks, partial payments, simultaneous refunds.
- [x] **S11-V3** Concurrent issue gives unique numbers; issued invoice cannot be updated.

## Exit gate

- [ ] **S11-G1** [HUMAN] Tax adviser and finance approve output before production.

## Do not

- Guess tax rates or rounding.
- Treat a browser redirect as proof of payment.
