# ServiceGrid: agent rules

    ServiceGrid lets independent service companies run a job from first call through dispatch, repair and
     payment. From one ticket a dispatcher must see: who owns the next action, when it is due, and what the
     customer has been told.

     1. Source of truth (highest first)
      1. The owner's written answers in docs/DECISIONS.md
      2. docs/ServiceGrid-PRD-and-Implementation-Plan.pdf
      3. docs/DOMAIN_RULES.md
      4. The current step file in docs/steps/
     If two sources conflict, or none covers a behaviour, STOP and ask. Record the question in docs/DECISIONS.md.
     Never invent business rules, tax rules, permissions or statuses.

     2. Work loop (every session)
      1. Read this file, PROGRESS.md, the current step file and the relevant domain rules.
      2. Inspect the existing code before writing. Do not assume what is there.
      3. Take ONE unchecked task. State a short plan and the files you will touch.
      4. Implement it with its tests.
      5. Run build, lint and tests. Read the output.
      6. Only if everything passes, change [ ] to [x] for that task.
      7. Run python scripts/progress.py, then add a log line to PROGRESS.md
     (date, task ID, command run, result).
      8. Commit: S03-T2: tenant context and row security.

     3. Checkbox rules
      • [ ] not done. [x] done and verified. [!] blocked (write why under the task).
      • Never tick a task that is partly done, stubbed, mocked in production code, or has failing or skipped tests.
      • [HUMAN] tasks and owner sign-offs are ticked only after the owner confirms in writing.
      • If a later change breaks a finished task, change it back to [ ].
      • Do not start step N+1 until step N's exit gate is fully ticked, unless the owner says so.

     4. Stack (do not substitute)
      • .NET 10 LTS, C#, ASP.NET Core Web API, EF Core 10, PostgreSQL with Npgsql
      • Angular (a currently supported release; check compatibility with Node and TypeScript), Angular Material,
         standalone components, reactive forms, lazy routes
      • SignalR, C# background worker, database outbox (NO message broker, NO microservices)
      • OpenID Connect with secure server-managed cookies, anti-forgery, MFA for privileged roles
      • Private object storage. Angular and API served from one origin
      • xUnit, Testcontainers (real PostgreSQL), Playwright
      • Pin SDK and package versions. Ask before adding any major dependency.

     5. Repository layout
      src/Api          HTTP endpoints, authentication, authorization, SignalR
      src/Modules      Tenancy, Workforce, CRM, Service, Scheduling, Inventory, Finance,
                       Messaging, Reporting, Automation (each owns commands, queries,
                       entities, EF mappings)
      src/Worker       scheduled tasks and outbox processing
      web/             Angular features and generated OpenAPI client
      tests/           unit, integration, end-to-end

     Modules share only API contracts and identifiers. Business rules live on the server.

     6. Invariants (never break these)
      1. Every company-owned row has tenant_id. Unique (tenant_id, id); composite foreign keys.
      2. Isolation is enforced twice: EF query filters AND PostgreSQL row security with a non-owner runtime role.
         Missing tenant context fails closed.
      3. Never trust a tenant ID from the client. Check it against active memberships.
      4. Cross-company record: 404. Denied action inside the company: 403.
      5. Overlapping bookings are prevented by the database, not only by application code.
      6. Retryable commands require Idempotency-Key. Edits check version (stale: 412).
      7. State change, audit entry and outbox row commit in one transaction.
      8. Money is decimal with explicit precision and currency. Never float/double.
      9. Issued invoices are immutable. Stock movements are append-only.
      10. Private notes never reach emails, PDFs or customer replies.
      11. Logs contain no secrets and no customer contact details.
      12. Store instants in UTC (timestamptz); display in the company timezone.

     7. Forbidden
      • Disabling or weakening tests, row security, authorization or lint rules to get a pass
      • Using the migration or owner database role at runtime
      • Editing an applied migration (add a new one)
      • Building "Later" features: full offline sync, route optimization, customer self-service, payroll, SaaS
         subscription billing
      • Building Inventory or Finance before the pilot gate (step 9)
      • Calling real email, WhatsApp or payment providers from tests
      • Deploying to production, sending real messages or deleting data without owner approval

     8. Definition of done (every feature)
      ☐ Server rule, authorization policy and validation
      ☐ Migration applies to an empty database and to the previous schema
      ☐ Tenant isolation test for every new table and endpoint
      ☐ ProblemDetails errors with stable code and trace ID
      ☐ OpenAPI updated and Angular client regenerated
      ☐ UI has loading, empty, error and conflict states; keyboard accessible
      ☐ Unit/integration tests pass; journey test where a user flow changed
     (This list is a template. Do not tick it here.)

     9. Report format at the end of a session
     Done (task IDs) / Test results / Not done and why / Questions for owner / Next task.
