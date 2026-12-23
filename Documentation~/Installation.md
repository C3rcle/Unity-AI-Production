# Codewhale AI Production Framework

Editor-only Unity package providing safety-first AI scene production infrastructure.

## Layout

- `Editor/Core/` — request processing, path guard, logging, JSON text helpers
- `Editor/Protocol/` — request DTO, response codes, JSON facade
- `Editor/Modules/` — scene, asset, build-settings, compile diagnostics, test cleanup
- `Editor/Adapters/` — `IProjectAdapter`, `ProjectProfile`, profile loader, version adapter, legacy workspace view
- `Editor/Menu/` — menu entry points
- `Documentation~/` — installation, configuration, protocol, development docs

## Installation

1. Copy `com.codewhale.ai-production` into `<Project>/Packages/` (embedded) or add via a `file:` / git reference in `manifest.json`.
2. Create `<Project>/ProjectSettings/AIProduction/ProjectProfile.json` (see `Documentation~/Configuration.md`).
3. Trigger `Assets/Refresh` in Unity.

## Safety model

- Every operation requires a valid `ProjectProfile.json`. Missing or invalid profile → `PROFILE_MISSING` / `PROFILE_INVALID`; operations are refused.
- Protected scenes are never saved, overwritten or deleted by the package.
- `dirtyPolicy=discard`, Build Settings removal and test cleanup are limited to prefixes configured in the profile.
- Build Settings append verifies that all original entries are preserved and restores the original list on mismatch.
- The package never writes `ProjectProfile.json` or `Documentation~`.
