# Owner decisions

The owner approved all thirteen defaults in writing during the prototype review.

| ID | Approved answer |
|---|---|
| D01 | Launch in India with INR. |
| D02 | One GST registration per company. |
| D03 | Online-only mobile access with safe retry. |
| D04 | One lead technician per visit. |
| D05 | Dispatchers use the Manager role. |
| D06 | Reopen Resolved tickets to Triaged. |
| D07 | Cancellation is final and allowed before resolution. |
| D08 | Manager or assigned technician can resume Waiting work with a note. |
| D09 | Add Canceled and No access visit states. |
| D10 | Pilot parts use free-text part and quantity with no stock effect. |
| D11 | Pilot uses deadlines and queues. Automate warnings in step 12. |
| D12 | Pilot emergency and overdue alerts are in-app only. |
| D13 | Technicians cannot create tickets or customers. |

## Pending

| ID | Decision | Needed by |
|---|---|---|
| D16 | Azure region, budget and backup retention | Before provisioning |
| D17 | WhatsApp Business and payment providers | Steps 11 and 12 |
| D18 | Tax adviser review of rounding, credit notes, invoice fields and e-invoicing | Step 11 |
| D19 | Retention and deletion rules | Step 14 |

## Development scope under delegated discretion

Proceed with Step 02 local engineering and CI while the human Step 01 items remain open. This exception ends before staging. Keep the draft role matrix for review, with no production grants. Verify field observations, samples and registrations before pilot use.

Recommended shortlist for evaluation only: Microsoft Entra External ID for OIDC, Azure Communication Services for email, Meta WhatsApp Cloud API and Razorpay for INR collections. Verify MFA, sender registration, Indian data handling, settlement reconciliation and costs before account creation. Prefer Azure Central India for staging subject to budget, regional availability and retention approval.

## Step 03 local development

The owner directed development to proceed while staging remains pending. Extend the sequencing exception to local Step 03 only. No staging, paid registrations or pilot sign-off implied.

D14 — Use Microsoft Entra External ID via tenant-specific OIDC discovery. Require explicit MFA evidence before privileged access. Fail closed where assurance cannot be verified. Configure and verify the issuer and claims with the registered tenant before rollout.

## Step 04 local implementation

Proceed locally under the owner's direction while prior external verification remains open. Require MFA to create companies and manage staff. Use Asia/Kolkata and empty hours and holiday calendars until the administrator configures them. Bind invitations to the OIDC issuer and exact subject. No provider registrations, deployments or messages are authorized by this exception.

## Step 05 local implementation

The owner directed local customer and ticket intake work to proceed while prior gates remain pending. Keep dispatch and external delivery out of scope. Administrators and managers with verified MFA can use the desk. Require a site at intake so the recorded address is unambiguous. Treat Indian ten-digit local numbers and +91 equivalents as the same contact. Preserve international prefixes on other numbers.

Local pilot examples for business-minute targets (first response / resolution) are High 120/480, Normal 240/960, Low 480/1440. Override under DeskTargets in runtime configuration. Review these values before pilot rollout. The current manager or administrator can take ownership or leave work unassigned. Manual replies are records of communications already made, with no external sending.

## Step 06 local implementation

Proceed with capacity and attendance while previous verification items remain open. Use company-local weekly hours, with an earlier end indicating the next day. Reject equal endpoints and overlapping shifts. Expiry is inclusive through the named local date. Subtract only the affected local holiday dates and approved leave intervals. Record punches at server time. A missed punch is a flag for review, never an inferred timestamp. No payroll or automatic changes to scheduled hours.

## Step 07 dispatch

The dispatcher supplies the service area at booking because existing site records have no area. Revalidate all comma-separated ticket skills and the area. Use a trailing travel buffer of zero minutes by default, set by Scheduling__BufferMinutes (0–240) and captured at booking or reschedule. Use the ticket duration for the visit. Leave and loss of technician membership flag affected bookings for manager review without freeing their slots until reassigned.

## Step 08 field work

D15 — Select Azure Communication Services Email for the pilot, pending sender registration and live verification. Local tests use synthetic addresses only. Keep dispatch instructions and parts separate from private ticket notes. Expose customer contact only during active assignments.

For follow-up or no access require a reason and future review instant. Keep the ticket owner if assigned, otherwise use the visiting technician. Start work on arrival. Record the technician's sign-off declaration or a reason for missing sign-off. Keep the resolution proposal in In progress until reviewed. Preserve the draft in memory during interrupted requests.

Use a dedicated private volume outside the web root for local field photos. Set Evidence__Root to its absolute path and Evidence__Socket to the local ClamAV Unix socket. Keep the volume accessible only to the app and its worker. Field completion accepts at most three JPEG or PNG files, up to 3 MiB each. Scan before writing. A missing scanner blocks the entire submission with photos. Recheck desk membership on every download. A managed production store and a live scanner test remain rollout prerequisites.

Explicitly enroll pilot companies in the worker using Worker__Tenants__0, Worker__Tenants__1 and so on, each a company UUID. An empty list leaves company work queued. Claim only an event ID and lease token inside the enrolled company, then use a fresh scoped transaction to publish. Leases expire after 60 seconds. Retry transient SQL failures with exponential backoff and isolate permanent data errors or eight failed attempts.

Booking mail is disabled unless a company has explicit worker settings under Mail__<company-uuid>__Enabled, Host, Sender and Key (same prefix for each). Use a secret store. Never enable in local or automated tests. Provider registration and owner permission to send are pending. The Azure Communication Services operation ID is stable on restart. Poll a lost submission response, then flag Unknown for investigation if polling is inconclusive. Accepted means provider success only. Customer receipt needs separate verification. Respect email preference and flag other contacts for staff follow-up.

A private volume belongs to exactly one database. Configure the worker with the same Evidence__Root as the API. On startup and every 12 hours it checks enrolled company directories. It removes only unreferenced UUID-named .sg-photo files older than 24 hours under the company write lock. Retention of linked evidence remains a pilot decision.

## Step 09 local preparation

Pilot customer CSV files contain one initial site per source ID. Use the exact header shown in the desk. Limit each batch to 500 rows and 1 MB in the browser. Never merge matching contacts automatically. Reject the whole batch on a duplicate or invalid row and revalidate on apply. Tests use synthetic companies only. Real pilot activation, retention approval and the inventory and finance gate remain pending.

Weekly operations metrics use seven company-local dates through the chosen date. Measure elapsed minutes from intake to the first booking for tickets opened that week that have a booking. Count completed visits by actual finish date. Compare it with the server documentation date. Default finish to submission for live updates and earlier records, and permit a reported finish between arrival and submission. Show current New, Triaged and Waiting work as outstanding backlog independently of the selected week. Empty samples have no rate or median.

Before resolution, manager cancellation releases active visits and queues a versioned cancellation for each. A return visit uses the same ticket. The lead on the most recent unsuccessful visit can resume Waiting work with a note. Require review notes for resolution and no outstanding visits. Reopened work preserves deadlines. After closure link a repeat issue to its original ticket at the same company, customer and site. Grant ticket photo uploads for ten minutes to one actor and one ticket.

## Steps 10–15 local engineering

The owner explicitly directed work through Step 15 after reviewing the pending pilot gate. This permits local implementation and synthetic testing before the preceding human gates. All human approvals remain open. Do not activate live stock consumption, tax rules, payments, provider messages, automatic booking or rollout under this sequencing exception. Use company-specific opt-in settings. Keep the existing pilot processes unchanged.

## Finance rehearsal

Use only synthetic draft and manual settlement records until D18 review. No default tax rate. Finance__<company UUID>__Rules__0 requires Start, End, Code, Rate and Approval. Refuse overlapping or missing rules and calculations requiring fractional paise. Only ordinary local or interstate treatment is implemented. The finance operator supplies the year, series, classification, place and documented taxable amount for the job. Source records are snapshotted. Manual payment and refund confirmations require finance access and supporting references. External settlement, statutory document generation and adviser sign-off remain open.

## Step 11 provider sandbox

Use Razorpay as the candidate payment integration for D17. No account was opened. The receiver at POST /hooks/razorpay/{account} stays disabled until Razorpay__<account>__Company and Razorpay__<account>__Secret are provided. Use a distinct random webhook secret of at least 32 characters per account from a secret store. Verify account ownership and configure the provider only after approval. Subscribe to payment.captured, refund.processed and refund.failed. The receiver verifies the signature over the exact request bytes and checks the signed account against the configured mapping. It records the provider reference and paise once per account and event ID. Finance can review the last 100 notices. Notices do not post money, retry payments or initiate refunds. Manual settlement requires a verified reference. Daily statement reconciliation and provider status polling are pending.
