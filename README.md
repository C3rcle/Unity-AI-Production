# Unity AI Production Framework

Editor-only Unity package providing safety-first execution infrastructure for AI-driven scene production.

## Positioning and security boundary

This package is a **safety execution layer inside an AI agent toolchain**. It is not an MCP server, transport, or replacement for a Unity MCP server.

- It governs only operations dispatched through its own request protocol (`ai_request.json` -> `AI Production / Process Request` -> `ai_response.json`).
- It does not intercept, monitor, or block external MCP tools, other editor scripts, file-system tools, version control, or manual edits in the Unity Editor.
- Protected scenes and protected paths are enforced only inside framework execution paths. This is not OS-level or file-system-level enforcement.
- The audit log is a request-level operation audit. It is not a complete history of project file changes and cannot prove who changed a file.

## Features

- **Fail-closed by default** — every operation requires a valid, project-owned `ProjectProfile.json`. Missing or invalid profile -> `PROFILE_MISSING` / `PROFILE_INVALID`, nothing runs.
- **Protected scenes** — listed scenes cannot be saved, overwritten or deleted by the framework. Protected-scene priority overrides test-cleanup and test-prefix rules. External tools and manual edits are outside this guarantee.
- **Exclusive creation** — scene/material creation refuses to overwrite anything that already exists.
- **Whitelisted destructive policies** — `dirtyPolicy=discard`, Build Settings removal and test cleanup are only permitted for configured test prefixes and validated cleanup roots. Protected paths take precedence and are re-checked when resolving final cleanup targets.
- **Verified writes** — Build Settings append verifies every original entry is preserved and restores the original list on mismatch.
- **Audit trail** — append-only JSONL operation audit. Mutating operations write a durably flushed `BEGIN` record (fail-closed: execution is refused with `AUDIT_UNAVAILABLE` if it cannot be persisted) and an `END` record with the real result; `END` failure is reported as `auditWarning` without falsifying the result. Read-only operations are best-effort with `auditWarning`. Reload-prone operations persist a pending-state file and are reconciled as `INTERRUPTED` (result `UNKNOWN`) after a domain reload or editor restart; recovery never re-runs operations. The audit log is a request-level operation audit, not a complete history of project file changes.
- **Diagnostics and baseline** — read-only `ai.selfcheck` (requires valid profile, normal audit) and `AI Production / Self Check` menu (console-only when profile is invalid), plus read-only verification of protected-scene content against a project-owned baseline (`ai.protectedBaseline.verify`, `BASELINE_MISSING` when absent). Baseline updates require an explicit menu action with human confirmation.
- **Zero runtime footprint** — Editor-only assembly (`C3rcle.AIProduction.Editor`); nothing ships in builds.

## Compatibility & support scope

This framework is **agent-agnostic**. It integrates through the documented file protocol (`ai_request.json` / `ai_response.json`) and the Unity menu trigger, so any agent, script, or human can drive it — the framework does not depend on a specific agent runtime. CodeWhale is the reference workflow the protocol and EditMode tests were developed against.

## Triggering — manual per-request execution model

**The framework executes one request at a time, only when the Unity menu item `AI Production / Process Request` is invoked by a human or an external orchestrator.** It is not an autonomous agent: there is no file watcher, no background service, no automatic request queue, and it does not poll for requests or run by itself.

"Unattended" or autonomous operation is therefore an **external orchestration concern, not a feature of this package**: any loop that writes requests and triggers the menu automatically is owned and built by the integrator, outside this framework's control and audit scope. The manual trigger is the required precondition for every request.

**Per-trigger semantics.** Each menu invocation processes the request file that exists at that moment — nothing more. There is no built-in request queue, no request de-duplication, no idempotent-consumption guarantee, and no concurrency guarantee across multiple agents or multiple trigger sources. Triggering the menu again for the same request file processes it again; callers (human or orchestrator) are responsible for avoiding duplicate triggers.

## How it works

The AI agent (or any orchestrator) writes a JSON request file, then triggers the menu command once:

```
<Project>/.ai-work/ai_request.json      -> {"op":"ai.scene.createExclusive","path":"Assets/Scenes/AI_Test_Level01.unity","requestId":"r-42"}
Unity menu: AI Production / Process Request
<Project>/.ai-work/ai_response.json     -> {"ok":true,"op":"...","code":"OK","data":{...}}
<Project>/.ai-logs/operations.jsonl     -> append-only operation audit log
```

The transport is the filesystem, which makes the protocol scriptable and deterministic. The framework does not watch the filesystem; a request is executed only when the menu item is invoked.

## Operations

| Group | Operations |
|---|---|
| Scenes | `ai.scene.pathStatus` · `ai.scene.dirtyStatus` · `ai.scene.createExclusive` · `ai.scene.saveTarget` · `ai.scene.openWithPolicy` |
| Assets | `ai.asset.pathExists` · `ai.asset.createFolder` · `ai.asset.createMaterialExclusive` · `ai.asset.refresh` · `ai.asset.guidAndRefs` |
| Build Settings | `ai.buildsettings.read` · `ai.buildsettings.append` · `ai.buildsettings.removeTestPath` |
| Diagnostics | `ai.compile.status` |
| Cleanup | `ai.test.cleanup` |
| Notes | `ai.log.append` |
| Diagnostics and baseline | `ai.selfcheck` (read-only; requires valid profile; covered by the normal audit) · `ai.protectedBaseline.verify` (read-only; `BASELINE_MISSING` when no baseline exists) |

`ai.status.summary` is output by the `AI Production / Status Summary` menu item. It is a read-only status/diagnostic query, is not a request-dispatch operation, and is not recorded in the operation audit log.

## Diagnostics and baseline

- **Self Check** has two entry points:
  - `ai.selfcheck`: a normal read-only operation that requires a valid profile and is covered by the normal operation audit.
  - `AI Production / Self Check` menu: read-only diagnostics that also run when the profile is missing or invalid. In that case it writes only to the Unity Console; it does not write the response file or the operation audit log, and does not guess log or response paths.
- **Protected Asset Baseline**: baseline file `ProjectSettings/AIProduction/ProtectedAssetBaseline.json`, owned by the Unity project and suitable for version control. Phase 1 covers `protectedScenes` only. `ai.protectedBaseline.verify` is read-only and reports missing, modified and added files. Updates require the explicit baseline-update menu action and human confirmation, and leave a reviewable change record. A hash proof demonstrates content difference only, not who changed a file. Drift is reported only; the framework never auto-restores files or blocks external modifications.

## Quick start

1. Install the package (embedded in `<Project>/Packages/` or via a git / `file:` reference in `manifest.json`) — see [Documentation~/Installation.md](Documentation~/Installation.md).
2. Create `<Project>/ProjectSettings/AIProduction/ProjectProfile.json` — see [Documentation~/Configuration.md](Documentation~/Configuration.md) and the ready-to-edit template in [Documentation~/Samples~/project.ai-production.json](Documentation~/Samples~/project.ai-production.json).
3. Trigger `Assets > Refresh` in Unity.
4. Send your first request:

   ```json
   {"op":"ai.scene.dirtyStatus","requestId":"r-1"}
   ```

   then run the menu item `AI Production / Process Request` and read `.ai-work/ai_response.json`.

## Project layout

```
Editor/Core/        request dispatch, path guard, audit logging, JSON helpers
Editor/Protocol/    request DTO, response codes, JSON facade
Editor/Modules/     scene, asset, build-settings, compile diagnostics, test cleanup
Editor/Adapters/    IProjectAdapter seam, ProjectProfile loader, version adapter
Editor/Menu/        menu entry points
Tests/Editor/       EditMode tests for the safety invariants
Documentation~/     installation, configuration, protocol and development docs
```

Project-specific rules (protected scenes, test prefixes, work/log locations) flow exclusively through the `IProjectAdapter` seam and its `ProjectProfile.json` — the framework itself contains no project identifiers and never writes the profile.

## Policy sources: default JSON adapter and trusted host adapter

Policy rules come from exactly one of two entry points, both validated fail-closed through `PolicyGate`:

1. **Default — project JSON adapter.** The project-owned `ProjectSettings/AIProduction/ProjectProfile.json`, loaded by `JsonProjectProfileAdapter`. This is what every install uses out of the box.
2. **Trusted host custom adapter.** Trusted compiled host code can register another `IProjectAdapter` in place of the default:

```csharp
PolicyRegistry.RegisterAdapter(() => new MyAdapter(), "my-editor-tool");
// PolicyRegistry.ClearAdapter(); restores the default JSON adapter
```

- Registration is C# host code only; request JSON, assets, MCP parameters and menu input cannot register or switch an adapter.
- All default entry points (menu, request dispatch, Self Check, audit recovery) resolve the same adapter through `ProjectPaths.Default` → `PolicyRegistry.ResolveAdapter()`.
- Register during editor startup (`[InitializeOnLoad]`) before requests run. Duplicate registration overrides the previous adapter with a Console warning; switching during execution is denied (`ADAPTER_SWITCH_DENIED`).
- Domain reload: registered instances are lost, `SessionState` keeps the registration marker, and the framework fails closed (`ADAPTER_UNAVAILABLE` / `CustomLostAfterReload`) until the host re-registers. A full Editor restart clears the marker and returns to the default JSON adapter; custom adapter identities are not persisted.
- Invalid initialization, invalid profiles, or an adapter whose reported fields disagree with its profile fail closed with `ADAPTER_UNAVAILABLE` / `ADAPTER_INVALID`; the framework never silently falls back to a looser policy.
- `ai.selfcheck` and `AI Production / Self Check` report the current adapter status, type and source.

## Compatibility

- Unity 2022.3 or newer (Built-in, URP and HDRP all work; the framework is pipeline-agnostic).
- Wire-format field names, operation names, response shape and log fields are a stable compatibility contract (schemaVersion 1). New fields are additive and optional.
- The operation audit log is not a complete project file-change history and does not cover external tools or manual editor changes.

## Known limitations

Disclosed limitations of the current version (0.4.x). Do not assume any of these are solved until documented otherwise.

- **Real Editor verification is incomplete.** Domain-reload reconciliation has EditMode coverage through a simulated reload seam, but has not been verified through a live Unity Editor reload. The additive-scene `dirtyPolicy=discard` flow has not been verified end-to-end in a live Editor session, and the current EditMode suite does not establish full integration coverage for this flow — only its policy predicates (discard-prefix matching, profile parsing, response codes) are unit-tested. Exercise both flows in your project before relying on them.
- **No automatic migration or legacy detection.** Self Check does not automatically detect the legacy package ID (`com.codewhale.ai-production`), duplicate package installations, or legacy namespace references (`Codewhale.AIProduction`). There is no auto-migration, self-migration, or automatic cleanup feature. Users must inspect their own package installation and update their own code references manually: package ID `com.codewhale.ai-production` → `com.c3rcle.ai-production`, namespace `Codewhale.AIProduction` → `C3rcle.AIProduction`.
- **Test coverage scope.** The EditMode suite (105 tests as of 0.4.0) runs inside the Unity Editor. It simulates domain reload via a test seam and therefore does not by itself prove real editor restart, real additive-scene loading, or player/runtime behavior. There are no PlayMode tests.
- **Protected Asset Baseline proves content difference only.** Baseline hashes can tell that a protected file changed, not who changed it. Drift is reported only — it is never auto-restored, blocked, or enforced at the file-system level.
- **Custom adapter lifecycle.** Registered adapters live only for the current editor domain. After a domain reload the framework fails closed (`ADAPTER_UNAVAILABLE`) until the host re-registers; a full Editor restart clears the registration marker entirely. Exactly one adapter per domain, registered from C# host code only — request JSON, assets, MCP parameters and menu input cannot register or switch adapters.
- **Audit boundary.** The operation audit covers only requests dispatched through the framework. External MCP tools, other editor scripts, file-system tools, version control and manual editor edits are invisible to it. It is a request-level operation log, not a complete project file-change history, and cannot prove who changed a file.
- **Protection is framework-internal.** Protected-scene and protected-path rules are enforced only inside framework execution paths. Nothing stops external tools, other scripts or humans from modifying those assets outside the framework.

## Documentation

- [Installation](Documentation~/Installation.md)
- [Configuration](Documentation~/Configuration.md)
- [Protocol](Documentation~/Protocol.md)
- [Development](Documentation~/Development.md)

## License

[MIT](LICENSE) © C3rcle — see also [NOTICE](NOTICE) for the compatibility notice.
