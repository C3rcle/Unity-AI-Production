# Configuration

Location (read-only for the package): `<Project>/ProjectSettings/AIProduction/ProjectProfile.json`

```json
{
  "schemaVersion": 1,
  "projectId": "EXAMPLE_PROJECT",
  "protectedScenes": ["Assets/Scenes/Main.unity"],
  "testScenePrefix": "Assets/Scenes/AI_Test_",
  "testAssetRoot": "Assets/AI_Production_Test",
  "probeScriptPath": "Assets/Scripts/AI_Test_CompileProbe.cs",
  "cleanupFallbackScenes": ["Assets/Scenes/Main.unity"],
  "allowedDiscardPrefixes": ["Assets/Scenes/AI_Test_"],
  "allowedBuildSettingsRemovePrefixes": ["Assets/Scenes/AI_Test_"],
  "workDir": ".ai-work",
  "logDir": ".ai-logs",
  "requestFile": "ai_request.json",
  "responseFile": "ai_response.json",
  "logFile": "operations.jsonl"
}
```

## Field notes

- `projectId` — required; used to namespace SessionState keys.
- `protectedScenes` — list of asset paths that cannot be saved, overwritten or deleted.
- `workDir` / `logDir` — relative paths are resolved against the project root. Each project therefore gets independent `.ai-work` and `.ai-logs` directories (no cross-project sharing).
- `requestFile`, `responseFile`, `logFile` — file names inside `workDir` / `logDir`.
- `cleanupFallbackScenes` — ordered list; cleanup opens the first one that exists.
- Empty protection lists are honoured as written but a missing profile is always refused.
