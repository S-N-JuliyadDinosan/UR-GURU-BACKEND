# UR GURU — backend handoff and conventions

## Development slices
- R0: Identity, Profiles, Catalog, Notifications, Safeguarding, AuditReporting, basic API, CI/CD and DB policy.
- R1: teacher marketplace: discovery/trials/classes/live sessions/resources/verified payments/payouts.
- R2: XACT: reviewed question bank, approved translations, attempts, scoring, papers, media.
- Product owner can revise R1/R2 delivery sequence; R0 controls cannot be skipped.

## Module code discipline
- `Api`: HTTP transport, versioned routes, role and object ownership checks, request contracts; no money or score calculations.
- `Application`: use cases, transactions, idempotency/retries orchestration, validation interfaces.
- `Domain`: entities, invariants, calculations, events; no SQL or HTTP SDK reference.
- `Infrastructure`: module-owned EF Core DbContext, migrations, external gateways and repository implementations.
- `Contracts`: stable public messages and interfaces consumed by other modules.
- No circular module project references; favor contracts and event messages.
- No direct cross-module writes to DB tables.

## Current API and database
- All 14 modules are registered. EF Core migrations created 71 ERD business tables and seven API support tables in the local development database.
- IDE-001–010, IDE-013–030 and PRO-001–035 have HTTP routes. IDE-011/012 await the SMS provider selected for a future phase.
- See [API setup and tracker status](API/README.md) for configuration, testing, and Swagger.
- Worker dispatch is still a placeholder. Do not treat `/health/live` as database or provider readiness.

## Security-first implementation order
1. Local login, user registration, session/refresh and MFA policies.
2. Role, teacher/student ownership and administrative permission checks.
3. Consent, guardian/safeguarding evidence access and privileged audit.
4. Database schema/constraints, backups, persistence encryption, secret store.
5. Payment webhook authentication and reconciliation with unique transaction identifiers.
6. Transactional outbox, leases, retries, deduplication and idempotency tests.
7. Rate limiting, validation, logging redaction, tracing and health/readiness probes.
8. Load, low-bandwidth, accessibility and multilingual academic validation.

## Branching
- Protected `main`; feature branches `feature/<domain>-<issue>`; PR review and CI required.
- Never commit secret-filled appsettings or vendor credentials.
- Keep environment variables in secret manager and secrets in CI secrets/vault.
- Review sample package versions and GitHub Action revisions regularly.

## Definition of ready for an API slice
Requirement + acceptance criteria + ownership + entity mapping + endpoint contract + negative/security tests + error handling + migration plan reviewed.
