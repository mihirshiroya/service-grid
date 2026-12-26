# Step 13: Dashboard and exports


Weeks: 16


Goal: Numbers that match the records.


Requires: Step 12


## Tasks

- [x] **S13-T1** Tenant-scoped reporting views and indexes (confirm views do not bypass row security).
- [ ] **S13-T2** Each metric exactly as in DOMAIN_RULES.md (GET /reports/{metric}).
- [x] **S13-T3** Filters, company-local month to date, refresh time, authorized drill-down.
- [x] **S13-T4** CSV export with same filters and cutoff; sanitize formula prefixes; reauthorize download.
- [x] **S13-T5** Financial detail only for administrators and accountants.

## Required tests

- [ ] **S13-V1** Fixture with canceled, reopened, overdue and refunded work matches hand-calculated values.
- [x] **S13-V2** CSV totals equal dashboard totals.
- [x] **S13-V3** Isolation tests on views and exports.

## Exit gate

- [ ] **S13-G1** [HUMAN] Finance approves net billed and cash totals separately.

## Do not

- Include GST in net billed revenue.
