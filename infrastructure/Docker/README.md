# Docker templates

Run from repository root:

```bash
docker build -f infrastructure/Docker/Dockerfile.api -t ur-guru-api:starter .
```

The image does not configure authentication or DB access. A non-Development start without valid issuer/audience is **deliberately rejected**. Only run it locally with `-e ASPNETCORE_ENVIRONMENT=Development` for smoke testing. Worker image is intentionally inert; not a functional outbox processor. No container compose is provided because payment/DB credentials and infrastructure ownership are still pending approval.
