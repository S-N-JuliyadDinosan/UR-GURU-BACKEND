$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__SqlServer = 'Server=(local)\SQLEXPRESS;Database=URGuru_Development;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;'

if (-not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) {
    throw 'sqlcmd is required to verify URGuru_Development before migration.'
}
$preflight = & sqlcmd -S '(local)\SQLEXPRESS' -E -b -h -1 -W -Q "SET NOCOUNT ON; SELECT DB_ID('URGuru_Development'); IF DB_ID('URGuru_Development') IS NOT NULL EXEC('USE [URGuru_Development]; SELECT COUNT(*) FROM sys.tables WHERE name NOT LIKE ''__EFMigrationsHistory%'';');"
if ($LASTEXITCODE -ne 0 -or $preflight.Count -lt 2 -or $preflight[0].Trim() -eq 'NULL') {
    throw 'Could not verify URGuru_Development.'
}
$tableCount = [int]$preflight[1].Trim()
if ($tableCount -gt 0) {
    $historyCount = & sqlcmd -S '(local)\SQLEXPRESS' -E -b -h -1 -W -d URGuru_Development -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM sys.tables WHERE name = '__EFMigrationsHistory';"
    if ($LASTEXITCODE -ne 0 -or [int]([string]$historyCount).Trim() -eq 0) {
        throw 'Database has tables without EF migration history. Inspect it before updating.'
    }
}

dotnet tool restore
if ($LASTEXITCODE -ne 0) { throw 'dotnet tool restore failed.' }
dotnet restore URGuru.sln
if ($LASTEXITCODE -ne 0) { throw 'dotnet restore failed.' }
dotnet build URGuru.sln --no-restore
if ($LASTEXITCODE -ne 0) { throw 'dotnet build failed.' }

$modules = @('Identity','Catalog','Profiles','Safeguarding','Classes','LiveSessions','LearningResources','Media','QuestionBank','Assessment','Commerce','Payouts','Notifications','AuditReporting')
foreach ($module in $modules) {
    Write-Host "Applying $module migration"
    dotnet tool run dotnet-ef database update --context "${module}DbContext" --project "src/Modules/$module/URGuru.Modules.$module.csproj" --startup-project src/URGuru.Api/URGuru.Api.csproj --no-build
    if ($LASTEXITCODE -ne 0) { throw "$module migration failed. Fix the error, then rerun this script." }
}
Write-Host 'Applying cross-module foreign keys'
dotnet tool run dotnet-ef database update --context CrossModuleDbContext --project src/URGuru.Api/URGuru.Api.csproj --startup-project src/URGuru.Api/URGuru.Api.csproj --no-build
if ($LASTEXITCODE -ne 0) { throw 'Cross-module foreign-key migration failed.' }

& sqlcmd -S '(local)\SQLEXPRESS' -E -b -d URGuru_Development -Q "SET NOCOUNT ON; SELECT COUNT(*) AS BusinessTables FROM sys.tables WHERE name <> '__EFMigrationsHistory'; SELECT COUNT(*) AS ForeignKeys FROM sys.foreign_keys; SELECT COUNT(*) AS MigrationHistories FROM sys.tables WHERE name = '__EFMigrationsHistory';"
if ($LASTEXITCODE -ne 0) { throw 'Post-migration verification failed.' }
