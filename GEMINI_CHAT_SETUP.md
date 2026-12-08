# Gemini student chat

The AI-03 student chat calls `POST /api/v1/ai/chat`. It requires an active student
login and allows six requests per student per minute on each API instance.
The server sends only the submitted conversation to Gemini, not student account
details. Chat is held in the page's memory; it is not persisted. Class transcripts
and study-note screens are still previews; this integration does not retrieve them.

## Visual Studio

Right-click **URGuru.Api → Manage User Secrets**. Merge this section with your
existing secrets (keep connection strings and other settings):

```json
"Gemini": {
  "ApiKey": "YOUR_NEW_PRIVATE_KEY",
  "Model": "gemini-flash-lite-latest"
}
```

Stop and start the API in Visual Studio, then refresh the frontend. This section
is a JSON fragment inside the existing root object. Do not commit the secrets file.

Older `gemini-2.5-*` model names can return Google HTTP 404 for newly created
accounts. The latest Flash Lite alias was verified with a live request during
setup. Google HTTP 503 indicates temporary provider unavailability; retry later.

## PowerShell

From `UR-GURU-BACKEND`, configure a new, private key in PowerShell:

```powershell
$env:Gemini__ApiKey = "YOUR_NEW_PRIVATE_KEY"
$env:Gemini__Model = "gemini-flash-lite-latest"
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:URGURU_DEMO_MODE = "true"
dotnet run --project src/URGuru.Api
```

Use `URGURU_DEMO_MODE` when your demo users are in `URGuru_Demo`. Start the
frontend normally, sign in as a student and open AI Learning Assistant → Ask AI.
Try a question in Tamil, English or Sinhala, then a follow-up referring to the
previous answer. Use New chat to clear the conversation.

`Gemini:ApiKey` and `Gemini:Model` are backend configuration keys. The model is
configurable because availability and quotas vary by Google project. Select a
currently available model with free quota in Google AI Studio. This app does not
enable billing or bypass provider quotas. Provider quota errors appear in chat.
Never put the key in Angular environment files or committed appsettings. For
deployment, use the host's secret settings. Revoke any previously exposed key.

Checks without real provider requests:

```powershell
dotnet test tests/URGuru.IntegrationTests --filter FullyQualifiedName~GeminiChatTests
```

Provider request/response mapping, sanitized errors, input validation and anonymous
access are tested with a fake HTTP handler / test host; no real key is required.
