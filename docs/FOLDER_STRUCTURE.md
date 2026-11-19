# Folder structure — repository overview

```text
UR-GURU-BACKEND/
├── URGuru.sln
├── global.json
├── Directory.Build.props
├── Directory.Packages.props
├── .editorconfig / .gitignore / .gitattributes / .dockerignore
├── .github/workflows/ci.yml
├── src/
│   ├── URGuru.Api/
│   │   ├── Program.cs
│   │   ├── appsettings.json / appsettings.Development.json
│   │   ├── Endpoints/ Authorization/ Middleware/ HealthChecks/ Configuration/
│   │   └── Properties/launchSettings.json
│   ├── BuildingBlocks/
│   │   ├── Core/ Eventing/ Security/ Observability/ Persistence/
│   │   └── URGuru.BuildingBlocks.csproj
│   ├── Modules/
│   │   ├── Identity/ Profiles/ Catalog/ Classes/ LiveSessions/
│   │   ├── LearningResources/ QuestionBank/ Assessment/ Media/
│   │   ├── Commerce/ Payouts/ Notifications/ Safeguarding/ AuditReporting/
│   │   └── (each module owns its <Module>.csproj, <Module>Module.cs, README)
│   ├── Integrations/
│   │   ├── Payments/ LiveClasses/ VideoDelivery/ ObjectStorage/
│   │   ├── Messaging/ IdentityVerification/
│   │   └── URGuru.Integrations.csproj
│   └── URGuru.Worker/
│       ├── Program.cs
│       ├── Jobs/ OutboxDispatcher/ Consumers/ RetryPolicies/
│       └── URGuru.Worker.csproj
├── tests/
│   ├── URGuru.UnitTests/  # actual xUnit test project
│   └── Integration/ Api/ Security/ Architecture/ Load/ # planned test suites
├── infrastructure/
│   ├── Docker/Dockerfile.api, Dockerfile.worker
│   └── AzureOrEquivalent/ CI-CD/ Monitoring/
└── docs/
    ├── ADR/ OpenAPI/ Database/ Security/ Deployment/
    ├── DEVELOPMENT_GUIDE.md
    ├── DEPENDENCY_MATRIX.md
    └── FOLDER_STRUCTURE.md
```

## Every `src/Modules/<Module>/` includes

```text
<Module>/
├── URGuru.Modules.<Module>.csproj
├── <Module>Module.cs                 # service registration stub
├── README.md
├── Api/Endpoints/
├── Application/
│   ├── Commands/ Queries/ DTOs/ Validators/ Policies/
├── Domain/
│   ├── Entities/ Events/ Rules/ Services/
├── Infrastructure/
│   ├── Persistence/Configurations/
│   ├── Persistence/Migrations/
│   ├── Repositories/ Consumers/
└── Contracts/
    ├── Commands/ Queries/ Events/
```

All `.gitkeep` files are placeholders. There is no generated business logic, EF model, controller, migration, webhook, or provider SDK yet.
