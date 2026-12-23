# Development

- Namespace: `Codewhale.AIProduction` (assembly `Codewhale.AIProduction.Editor`, Editor-only).
- `IProjectAdapter` is the only seam for project-specific behaviour; modules must not hardcode scene paths, prefixes or directories.
- Trusted host code may register a custom `IProjectAdapter` via `PolicyRegistry.RegisterAdapter(factory, source)`; `PolicyRegistry.ClearAdapter()` restores the default `JsonProjectProfileAdapter`. All default entry points (menu, request dispatch, Self Check, audit recovery) resolve through `ProjectPaths.Default` → `PolicyRegistry.ResolveAdapter()`.
- Registration is never accepted from request JSON, assets, MCP parameters or menu input. Duplicate registration overrides the previous adapter with a Unity Console warning. Registration is denied while a request is executing (`ADAPTER_SWITCH_DENIED`).
- Domain reload clears registered instances while `SessionState` keeps the registration marker: until the host re-registers in the new domain, resolution fails closed with `ADAPTER_UNAVAILABLE`. A full Unity Editor restart clears `SessionState` and returns to the default JSON adapter. Custom adapter identities are not persisted.
- Every dispatch runs through `PolicyGate.LoadProfile`: null/invalid adapter, `LoadProfile` exceptions, null results, profile validation failures, or adapter/profile inconsistencies (`testScenePrefix`, `testAssetRoot`, `probeScriptPath`, protected-scene classification, cleanup scope) are refused with `ADAPTER_UNAVAILABLE` / `ADAPTER_INVALID`.
- `UnityVersionAdapter` holds version-sensitive API usage.
- Protocol DTO field names, operation names, response shape and log fields are a stable schemaVersion 1 compatibility contract. New fields are additive and optional.
- Keep the package free of project identifiers; project data lives only in `ProjectProfile.json`.
- Protected scenes override test prefixes and cleanup rules; overlap is not a profile error.
- Operation audit: the approved contract is two-phase `BEGIN` / `END` records for mutating operations (fail-closed before execution), best-effort for read-only operations, and explicit `auditWarning` information on `END` failure without changing the real operation result. Do not describe the audit log as a complete file-change history.
- Status queries (`ai.status.summary`) and console-only Self Check output are not operation audit entries.
- After code edits, run EditMode tests (`Tests/Editor/`) and check the Unity console for errors. Do not skip, delete or weaken tests to obtain a pass.
- Do not introduce a background watcher or automatic request loop without an approved decision.
