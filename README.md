# Codewhale AI Production Framework

Editor-only Unity package providing **safety-first AI-driven scene production infrastructure**.

Most AI-to-Unity bridges (MCP servers and similar tools) optimize for *capability*: they expose as many editor entry points as possible to the agent. This package optimizes for the opposite problem: once an AI agent can modify your project, **what stops it from overwriting your real scenes?** The answer here is a fail-closed permission layer with auditable operations — designed so an unattended agent can run long production sessions without ever touching assets the project owner marked off-limits.

- ✅ **Fail-closed by default** — every operation requires a valid, project-owned `ProjectProfile.json`. Missing or invalid profile → `PROFILE_MISSING` / `PROFILE_INVALID`, nothing runs.
- ✅ **Protected scenes** — listed scenes can never be saved, overwritten or deleted by the framework.
- ✅ **Exclusive creation** — scene/material creation refuses to overwrite anything that already exists.
- ✅ **Whitelisted destructive policies** — `dirtyPolicy=discard`, Build Settings removal and test cleanup are only permitted for configured test prefixes.
- ✅ **Verified writes** — Build Settings append verifies every original entry is preserved and restores the original list on mismatch.
- ✅ **Full audit trail** — every operation is logged (append-only JSONL) with request id, arguments, result code, duration and before/after editor state snapshots.
- ✅ **Zero runtime footprint** — Editor-only assembly (`Codewhale.AIProduction.Editor`); nothing ships in builds.

## Compatibility & support scope

This framework is **explicitly developed and adapted for the CodeWhale agent workflow**.

- ✅ **CodeWhale agent** — first-class target: the file protocol, safety policies and EditMode test suite are designed and validated against it.
- ⚠️ **Other agents** — adaptation is **not guaranteed**. They may integrate through the documented file protocol (`ai_request.json` / menu triggers), but behavior, safety coverage and support are not assured. See the compatibility notice in [LICENSE](LICENSE).

## How it works

The AI agent (or any orchestrator) writes a JSON request file, then triggers the menu command once:

```
<Project>/.ai-work/ai_request.json      → {"op":"ai.scene.createExclusive","path":"Assets/Scenes/AI_Test_Level01.unity","requestId":"r-42"}
Unity menu: AI Production / Process Request
<Project>/.ai-work/ai_response.json     → {"ok":true,"op":"...","code":"OK","data":{...}}
<Project>/.ai-logs/operations.jsonl     → append-only audit log
```

No sockets, no background processes — the transport is the filesystem, which makes the protocol trivially scriptable and deterministic.

## Operations

| Group | Operations |
|---|---|
| Scenes | `ai.scene.pathStatus` · `ai.scene.dirtyStatus` · `ai.scene.createExclusive` · `ai.scene.saveTarget` · `ai.scene.openWithPolicy` |
| Assets | `ai.asset.pathExists` · `ai.asset.createFolder` · `ai.asset.createMaterialExclusive` · `ai.asset.refresh` · `ai.asset.guidAndRefs` |
| Build Settings | `ai.buildsettings.read` · `ai.buildsettings.append` · `ai.buildsettings.removeTestPath` |
| Diagnostics | `ai.compile.status` |
| Cleanup | `ai.test.cleanup` |
| Notes | `ai.log.append` |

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

## Compatibility

- Unity 2022.3 or newer (Built-in, URP and HDRP all work; the framework is pipeline-agnostic).
- Wire-format field names, operation names, response shape and log fields are a stable compatibility contract (schemaVersion 1).

## Documentation

- [Installation](Documentation~/Installation.md)
- [Configuration](Documentation~/Configuration.md)
- [Protocol](Documentation~/Protocol.md)
- [Development](Documentation~/Development.md)

## License

[MIT](LICENSE) © C3rcle
