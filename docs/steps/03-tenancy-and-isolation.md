# Step 03: Sign-in and company isolation


Weeks: 3


Goal: No company can ever reach another company's data.


Requires: Step 2; D05, D14


## Tasks

- [x] **S03-T1** Model Identity, Membership (unique per identity and company), Company, Role.
- [ ] **S03-T2** OpenID Connect sign-in with server-managed cookies, anti-forgery and MFA for privileged roles.
- [ ] **S03-T3** GET /api/v1/me/memberships and POST /api/v1/session/company.
- [ ] **S03-T4** Set tenant context inside each transaction: set_config('app.tenant_id', <id>, true). Never session-wide.
- [ ] **S03-T5** EF query filters plus row security (ENABLE and FORCE) on every tenant table; missing context returns nothing and rejects writes.
- [ ] **S03-T6** Allow the membership lookup before a company is chosen through a narrow identity-scoped policy.
- [ ] **S03-T7** Composite unique (tenant_id, id) and composite foreign keys.
- [ ] **S03-T8** Authorization policy per action; 403 vs 404 behaviour; log denied attempts without record contents.
- [ ] **S03-T9** Namespace cache keys and object paths by tenant; authorize before issuing short-lived file links.
- [ ] **S03-T10** Worker claims minimal job metadata, then opens a new company scope for the work.

## Required tests

- [ ] **S03-V1** Seed two companies with identical ticket numbers and one shared user.
- [ ] **S03-V2** Substituted IDs fail for records, files, exports and events.
- [ ] **S03-V3** Reused pooled connections never carry the previous tenant.
- [ ] **S03-V4** Tests connect as the runtime role, not the owner.

## Exit gate

- [ ] **S03-G1** Isolation suite runs in CI. Any cross-company access blocks all further work.

## Do not

- Rely on EF filters alone.
- Use a superuser or BYPASSRLS role in tests.
