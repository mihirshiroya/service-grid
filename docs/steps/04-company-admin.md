# Step 04: Company setup, staff and branding


Weeks: 3


Goal: Administrators can set up a company and manage staff safely.


Requires: Step 3


## Tasks

- [x] **S04-T1** Create company, first administrator and default settings in one transaction.
- [ ] **S04-T2** Settings: legal and display names, timezone, business hours, holidays, logo, accent colour, support address.
- [ ] **S04-T3** Branded email and invoice preview with accessible fallbacks for missing assets or poor contrast.
- [x] **S04-T4** POST /invitations: single use, 48-hour expiry, bound to the invited identity.
- [x] **S04-T5** PATCH /employees/{id}: roles and revocation; protect the last administrator, including concurrent requests.
- [ ] **S04-T6** Revocation ends access on the next request and disconnects live sessions.
- [ ] **S04-T7** Audit role changes: actor, company, time, before and after.
- [ ] **S04-T8** Angular: company switcher, active company on every screen, role-aware menus, employee forms.
- [ ] **S04-T9** On company switch clear lists, drafts and subscriptions; warn about unsaved changes.

## Required tests

- [x] **S04-V1** Expired, reused and wrong-identity invitations fail.
- [x] **S04-V2** Revoked member is denied on the next request.
- [ ] **S04-V3** Playwright: switching company never shows mixed data.

## Exit gate

- [ ] **S04-G1** An administrator can onboard a company with no database edits.

## Do not

- Treat hidden menu items as authorization.
