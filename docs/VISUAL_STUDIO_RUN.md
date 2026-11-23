# Run UR GURU in Visual Studio

1. Install Visual Studio with the **ASP.NET and web development** workload and the .NET 10 SDK. Open `URGuru.sln`.
2. Start the local **SQL Server Express** instance named `SQLEXPRESS`. The Development connection string in `src/URGuru.Api/appsettings.Development.json` uses Windows Authentication and the `URGuru_Development` database.
3. If this is a new database, review `docs/Database/MIGRATION_GUIDE.md` and apply the migrations. Do not delete an existing database to fix startup errors.
4. In Solution Explorer, right-click `URGuru.Api` and select **Set as Startup Project**. Select the `URGuru.Api` launch profile and press **F5**. The profile sets `ASPNETCORE_ENVIRONMENT=Development` and opens `https://localhost:7080/swagger`.
5. If the development certificate is not trusted, run `dotnet dev-certs https --trust` from a normal terminal and restart Visual Studio.

Verify `https://localhost:7080/health/live` and `https://localhost:7080/openapi/v1.json`. The health endpoint checks only the process. `GET /api/v1/teachers/?page=1` exercises the local database and should return HTTP 200 with a paged JSON response, even when there are no teachers yet.

For a command-line check from the repository root:

```powershell
dotnet restore URGuru.sln
dotnet build URGuru.sln --configuration Release --no-restore
dotnet test URGuru.sln --configuration Release --no-build --no-restore
dotnet run --project src/URGuru.Api/URGuru.Api.csproj
```

`Email:Smtp:Host` and `Email:Smtp:From` are needed for email verification and password reset, but the API can start without them. Follow `docs/API/README.md` to set local secrets. If a database route returns HTTP 500, check the application log for the SQL exception and confirm the instance name, Windows account permissions, database and encryption settings. The project does not auto-migrate on startup.

If Visual Studio reports `MSB3021` or `MSB3027` while copying an API DLL, stop an already running `URGuru.Api` debugging session before rebuilding. A running Debug process can hold those output files open.
