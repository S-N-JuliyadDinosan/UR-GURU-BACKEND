# UR GURU Live Class Development Demo

This is an isolated development demo harness for verifying two-user LiveKit sessions against the local UR GURU API.

## Prerequisites
1. Configure LiveKit secrets in `URGuru.Api` user-secrets (never commit secrets):
   ```powershell
   dotnet user-secrets set "LiveKit:Url" "wss://ur-guru-dev-we56t21i.livekit.cloud" --project src/URGuru.Api/URGuru.Api.csproj
   dotnet user-secrets set "LiveKit:ApiKey" "<YOUR_LIVEKIT_API_KEY>" --project src/URGuru.Api/URGuru.Api.csproj
   dotnet user-secrets set "LiveKit:ApiSecret" "<YOUR_LIVEKIT_API_SECRET>" --project src/URGuru.Api/URGuru.Api.csproj
   ```
2. Start `URGuru.Api` in `Development`:
   ```powershell
   dotnet run --project src/URGuru.Api/URGuru.Api.csproj
   ```
3. Serve this directory on `http://localhost:4200` (already permitted in `appsettings.Development.json` CORS):
   ```powershell
   python -m http.server 4200 --directory demo/live-class-demo
   ```

## Two-Browser Verification Flow
1. Open `http://localhost:4200` in Tab 1 (Teacher) and Tab 2 (Enrolled Student).
2. Log in with each account.
3. Teacher enters a `BatchId`, schedules a session (`Starts In: 0`), and clicks **Join**.
4. Student clicks **Load Sessions** and **Join**.
5. Confirm camera/mic start **OFF** on both sides, then toggle Camera/Mic and Teacher Screen Share.
6. Teacher enters the student's `StudentProfileId` and clicks **Grant Screen Share** / **Revoke Screen Share** to verify live permission updates.
7. Click **Leave** or **End Session**.

## Follow-up Enhancements (Out of Scope for v1)
- In-room text chat
- Hand-raise queue
