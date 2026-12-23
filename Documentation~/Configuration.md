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
- `protectedScenes` — asset paths that the framework must never save, overwrite or delete. Protected-scene priority is higher than test-cleanup and test-prefix rules.
- `workDir` / `logDir` — relative paths are resolved against the project root. Each project therefore gets independent `.ai-work` and `.ai-logs` directories (no cross-project sharing).
- `requestFile`, `responseFile`, `logFile` — file names inside `workDir` / `logDir`.
- `cleanupFallbackScenes` — ordered list; cleanup opens the first one that exists. These are opened, never deleted; listing a protected scene here is not a conflict.
- Empty protection lists are honoured as written but a missing profile is always refused.

## Protected-scene priority and path rules

- A scene path that matches both a protected scene and a test prefix is still protected. The overlap does not by itself make the profile invalid. Cleanup and discard resolve final targets and re-check protected paths before acting.
- Cleanup scopes must not overlap protected paths. `testAssetRoot` must be scoped under `Assets/` (not `Assets`, not `Assets/Scenes`, not a parent of a protected scene). `probeScriptPath` must be an `Assets/` `.cs` script and must not equal a protected path.
- Paths are compared case-insensitively after normalization. Profile-owned asset paths should use forward slashes and start with `Assets/`.
- Validation failures return `PROFILE_INVALID` with additive structured `data.errors` entries (`field`, `reason`, `suggestion`) and the top-level `message` summarizes the first error. The stable codes `PROFILE_INVALID` and `PROFILE_MISSING` remain unchanged.

## Protected Asset Baseline

Baseline file: `ProjectSettings/AIProduction/ProtectedAssetBaseline.json`. It is owned by the Unity project and can be committed to version control. Phase 1 covers `protectedScenes` only. Verification is read-only via `ai.protectedBaseline.verify` (returns `BASELINE_MISSING` when absent) or the `AI Production/Baseline/Verify Protected Assets` menu (console output). Baseline updates require the explicit `AI Production/Baseline/Update Protected Assets (Confirm)` menu action with human confirmation and append a reviewable change record. A hash proves content difference only, not who changed a file; drift is reported only and never auto-restored or blocked.
