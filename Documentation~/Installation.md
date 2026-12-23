# Unity AI Production Framework

Editor-only Unity package providing safety-first execution infrastructure for AI scene production.

## Layout

- `Editor/Core/` — request processing, path guard, logging, JSON text helpers
- `Editor/Protocol/` — request DTO, response codes, JSON facade
- `Editor/Modules/` — scene, asset, build-settings, compile diagnostics, test cleanup
- `Editor/Adapters/` — `IProjectAdapter`, `ProjectProfile`, profile loader, version adapter, legacy workspace view
- `Editor/Menu/` — menu entry points
- `Documentation~/` — installation, configuration, protocol, development docs

## Installation

1. Copy `com.c3rcle.ai-production` into `<Project>/Packages/` (embedded) or add via a `file:` / git reference in `manifest.json`.

> **Upgrading from 0.3.x and earlier (`com.codewhale.ai-production`)?** This is a **breaking rename** — the package ID, root namespace and assembly names changed to `com.c3rcle.ai-production` / `C3rcle.AIProduction`. Unity Package Manager treats it as a different package: delete the old `Packages/com.codewhale.ai-production` folder first (UPM will not migrate it), re-add the new package, then replace all `using Codewhale.AIProduction;` with `using C3rcle.AIProduction;` in your own code, and refresh. Project data paths (`ProjectSettings/AIProduction/`, `.ai-work/`, `.ai-logs/`) and the `AI Production/*` menu names are unchanged and survive the upgrade.
>
> **Do not keep both packages installed at the same time.** The old `com.codewhale.ai-production` and the new `com.c3rcle.ai-production` are functionally the same framework: installing both duplicates the `AI Production/*` menu and makes two assemblies write to the same data paths (`ProjectSettings/AIProduction/`, `.ai-work/`, `.ai-logs/`). Remove the old package before (or immediately after) adding the new one. To keep the old version available without running it, pin the git tag `v0.3.0` in a separate project instead.
>
> **There is no automatic migration or legacy detection.** Self Check does not detect the legacy package ID (`com.codewhale.ai-production`), duplicate installations, or legacy namespace references (`Codewhale.AIProduction`). Inspect your `Packages/` folder and your own `using` statements manually; references to update: `com.codewhale.ai-production` → `com.c3rcle.ai-production`, `Codewhale.AIProduction` → `C3rcle.AIProduction`.
2. Create `<Project>/ProjectSettings/AIProduction/ProjectProfile.json` (see `Documentation~/Configuration.md`).
3. Trigger `Assets/Refresh` in Unity.

## Triggering

Requests are executed only when the menu item `AI Production / Process Request` is invoked, directly or by an external orchestrator. There is no file watcher, background service or automatic request queue.

## Safety model

- Every operation requires a valid `ProjectProfile.json`. Missing or invalid profile -> `PROFILE_MISSING` / `PROFILE_INVALID`; operations are refused.
- Protected scenes are never saved, overwritten or deleted by the framework. This protection applies only to operations dispatched through the framework; external MCP tools, other editor scripts, file-system tools and manual editor edits are outside framework control. It is not OS-level enforcement.
- Protected-scene priority overrides test prefixes and cleanup rules; overlaps between a protected scene and a test prefix do not make the profile invalid.
- `dirtyPolicy=discard`, Build Settings removal and test cleanup are limited to prefixes configured in the profile and validated cleanup roots.
- Build Settings append verifies that all original entries are preserved and restores the original list on mismatch.
- The package never writes `ProjectProfile.json` or `Documentation~`. Baseline updates are the only approved package write to project configuration and require an explicit menu action with human confirmation.
- The operation audit log is a request-level audit, not a complete project file-change history.

## Diagnostics

- `AI Production / Status Summary`: read-only status query, not an operation audit entry.
- `AI Production / Self Check` and `ai.selfcheck`: read-only diagnostics. `ai.selfcheck` requires a valid profile and is audited normally; the menu entry also runs when the profile is missing or invalid and then writes only to the Unity Console.
