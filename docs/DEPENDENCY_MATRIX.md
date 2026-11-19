# NuGet and infrastructure dependency matrix

## Included and referenced (pinned centrally)

| Package | Version | Project(s) | Purpose |
|---|---|---|---|
| Microsoft.AspNetCore.OpenApi | 10.0.15 | URGuru.Api | Development OpenAPI JSON |
| Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.15 | URGuru.Api | JwtBearer validation; requires trusted issuer |
| Microsoft.EntityFrameworkCore.SqlServer | 10.0.15 | 14 modules | SQL Server / Azure SQL EF provider (DbContexts TODO) |
| Microsoft.EntityFrameworkCore.Design | 10.0.15 | URGuru.Api | Design-time migrations support |
| Microsoft.Extensions.Hosting | 10.0.15 | URGuru.Worker | Background host |
| Microsoft.NET.Test.Sdk | 18.0.0 | UnitTests | .NET test host |
| xunit | 2.9.3 | UnitTests | Test framework |
| xunit.runner.visualstudio | 3.1.5 | UnitTests | VSTest adapter |

## Available from ASP.NET Core shared framework (no extra NuGet)
Dependency injection, configuration, options, core logs, CORS, authorization, health checks, ProblemDetails, routing, minimal APIs.

## Vendor choices **not installed**
- Payment provider: select Sri Lanka-compatible gateway and verify webhook, payouts, fee/refund handling first.
- Live video: select LiveKit/Agora/other after performance, privacy and pricing evaluation.
- VOD, transcoding and object storage: contract for upload/scan/rights/review/signed playback first.
- Messaging: SMS/email provider, local delivery reliability and consent policy first.
- Redis/YARP/Service Bus: performance and scale evidence required; not a prerequisite for a modular monolith.
- AI/LLM/transcription: later-release features; do not install for R0.

## EF migrations workflow — after approved ERD
- Choose and freeze exact schemas/entity constraints per module.
- Add module DbContexts and design-time factories as needed.
- Use `dotnet-ef` with correct project/startup project after implementing each DbContext.
- Never run automatic migrations during API startup in production.
