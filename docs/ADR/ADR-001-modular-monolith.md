# ADR-001 — Modular monolith (proposed / awaiting sign-off)

**Context:** Early-stage UR GURU backend supports marketplace + XACT; small engineering team; several policies/providers not yet approved.

**Decision:** ASP.NET Core API + module libraries compiled into a single deployable monolith, with independently runnable optional worker. Modules own data and contracts. Use module-owned SQL schemas and transactional outbox for relevant side effects after implementation.

**Consequences:** Fewer services and operations; module boundaries enforced in code reviews/tests. Scaling and later extraction require documented module contracts; no distributed transactions or cross-module direct table writes.
