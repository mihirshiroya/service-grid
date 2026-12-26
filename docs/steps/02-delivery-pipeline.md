# Step 02: Solution skeleton and delivery pipeline


Weeks: 2


Goal: A request reaches the API and the worker processes an event, through CI.


Requires: Step 1 decisions


## Tasks

- [x] **S02-T1** Create the .NET solution with src/Api, src/Modules/*, src/Worker and tests/; pin the SDK in global.json and use central package versions.
- [x] **S02-T2** Create the Angular workspace in web/ (strict mode, Angular Material, lazy routes); pin Node and lock dependencies.
- [x] **S02-T3** Add docker-compose for PostgreSQL; separate migration role and non-owner runtime role.
- [x] **S02-T4** Enable nullable reference types, environment settings and secret storage (no secrets in git).
- [x] **S02-T5** Add health checks, structured logging, request IDs and ProblemDetails handling.
- [x] **S02-T6** Set up OpenAPI and generated Angular client.
- [ ] **S02-T7** CI on each pull request: locked restore, build, lint, test, OpenAPI diff, migrations on a fresh database.
- [x] **S02-T8** Minimal outbox table and worker loop handling a synthetic event.
- [ ] **S02-T9** Record exact build, test, run and migrate commands in docs/COMMANDS.md.
- [ ] **S02-T10** Deploy to staging (needs owner approval and D16).

## Required tests

- [ ] **S02-V1** CI passes from a clean clone.
- [ ] **S02-V2** A browser request reaches the API; the worker processes the synthetic event once.

## Exit gate

- [ ] **S02-G1** Staging works and the project estimate has been reviewed again.

## Do not

- Add business features.
- Add a message broker.
