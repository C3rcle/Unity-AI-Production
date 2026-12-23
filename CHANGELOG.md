# Changelog

All notable changes to this package are documented in this file. The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [0.4.1] - 2026-12-23

### Changed — disclosures only (no code changes)

- **Domain-reload reconciliation** has EditMode coverage through a simulated reload seam; it has not been verified through a real Unity Editor domain reload end-to-end.
- **Additive-scene `dirtyPolicy=discard`** has only partial policy-predicate tests (discard-prefix matching, profile parsing, response codes). The full scene flow has no automated integration coverage and no real Editor end-to-end verification. Implementation logic in `SceneModule` must not be read as test coverage.
- Disclosed that Self Check has **no automatic migration or legacy detection**: it does not detect the legacy package ID (`com.codewhale.ai-production`), duplicate installations, or legacy namespace references (`Codewhale.AIProduction`); migration is manual.
- README now states the execution model explicitly: manual, per-request processing triggered by the `AI Production / Process Request` menu; unattended/autonomous loops are external orchestration, not a package feature. Per-trigger semantics are disclosed: no built-in request queue, no de-duplication or idempotency guarantee, no cross-agent concurrency guarantee, and repeated triggers re-process the same request.
- Restored a full **Known limitations** section in the README: incomplete real-Editor verification (domain-reload reconciliation and additive discard flow are covered by a simulated reload seam only), test coverage scope (in-editor EditMode suite, no PlayMode tests), Protected Asset Baseline boundaries (content-difference proof only, drift reported but never auto-restored or blocked), custom adapter lifecycle (per-domain, fails closed after reload, C#-only registration), audit boundary (request-level only, external tools and manual edits invisible) and framework-internal protection scope.
- Installation guide now warns against keeping `com.codewhale.ai-production` and `com.c3rcle.ai-production` installed simultaneously (duplicated menu, concurrent writers to the same data paths).

## [0.4.0] - 2026-12-23

### Changed — BREAKING

- **Brand prefix migration: `Codewhale` → `C3rcle`.** Package ID `com.codewhale.ai-production` → `com.c3rcle.ai-production`; root namespace and assembly names `Codewhale.AIProduction(.Tests.Editor)` → `C3rcle.AIProduction(.Tests.Editor)`; display name is now "Unity AI Production Framework"; author is C3rcle. Functionality, protocol, operation names, response codes and log format are unchanged (schemaVersion 1 intact).
- **Upgrade steps (existing installs will not migrate automatically):** delete the old `Packages/com.codewhale.ai-production` folder → re-add the package under its new ID (embedded copy or git reference) → replace `using Codewhale.AIProduction;` with `using C3rcle.AIProduction;` in host code → `Assets > Refresh`. Project data paths (`ProjectSettings/AIProduction/`, `.ai-work/`, `.ai-logs/`) and menu names are unchanged.
- `CodeWhale` remains referenced only as the agent ecosystem / reference workflow the protocol and tests were developed against.

## [0.3.0] - 2026-12-23

### Added

- Trusted host adapter registration: `PolicyRegistry.RegisterAdapter(factory, source)` and `ClearAdapter()`; default remains `JsonProjectProfileAdapter` at `ProjectSettings/AIProduction/ProjectProfile.json`. All default entry points (menu, request dispatch, Self Check, audit recovery) resolve through the same registry.
- Unified `PolicyGate` fail-closed validation shared by all adapters; `ADAPTER_UNAVAILABLE`, `ADAPTER_INVALID`, `ADAPTER_SWITCH_DENIED` response codes; structured profile validation errors (`field`, `reason`, `suggestion`).
- Two-phase operation audit: durable `BEGIN` before mutating operations (fail-closed `AUDIT_UNAVAILABLE` when persistence fails), `END` with the real result, `auditWarning` when `END` persistence fails; read-only operations remain best-effort with `auditWarning`.
- Domain-reload / editor-restart reconciliation for reload-prone operations (`pending_operation.json`); unresolved operations are marked `INTERRUPTED` / `UNKNOWN` without re-running them.
- `ai.selfcheck` read-only operation and `AI Production / Self Check` menu (console-only when profile is invalid).
- `ai.protectedBaseline.verify` read-only verification against project-owned `ProjectSettings/AIProduction/ProtectedAssetBaseline.json`; explicit confirmed baseline update menu and change record.
- Build Settings append refuses protected scenes (`PROTECTED_PATH`); runtime cleanup scope guard and final-target protected checks; `DISCARD_FAILED` code.
- Policy adapter status, type and source reported by `ai.selfcheck` and `status.summary`.

### Changed

- Compatibility notice moved from `LICENSE` to a standalone `NOTICE` file so GitHub license detection reports MIT; the notice text itself is unchanged.
- Documentation now states the security boundary (framework-internal protection only, not OS-level; external MCP/manual edits outside framework control), the request-level audit scope, the manual menu trigger precondition, and agent-agnostic compatibility.
- `ProjectProfile` validation rejects unsupported `schemaVersion`, invalid asset paths, over-broad `testAssetRoot`, and cleanup scope overlapping protected paths.
- `ai.log.append` audit `args` now includes the request `text`.
- Additive `dirtyPolicy=discard` explicitly closes and verifies dirty scenes before reporting `discarded`.

### Fixed

- `ai.log.append` request `text` was not persisted in the operation audit log.
- Additive `dirtyPolicy=discard` could report `discarded` without actually discarding dirty scenes.

### Known limitations

- Real Unity Domain Reload recovery has not been manually verified end-to-end; it is covered by state-machine EditMode tests only.
- Real additive/discard scene flow has not been manually verified in a live Unity scene; logic is covered by EditMode tests.
- Operation audit covers only framework-dispatched requests; external MCP tools, editor scripts, file-system tools and manual edits are not captured. Baseline hashes prove content difference only, not who changed a file.
- Custom adapters are not persisted across a full editor restart; after a domain reload the host must re-register or the framework fails closed until it does. One adapter per editor domain; registration is C# host code only.

## [0.2.0] - 2026-12

### Added

- Compatibility notice: updated to state the framework is agent-agnostic and integrates through the documented file protocol / menu trigger (CodeWhale is the reference workflow).
- Open-source release preparation: LICENSE (MIT), README, changelog, and EditMode tests covering the core safety invariants.

### Changed

- Removed project-identifying content from code comments and documentation; all project data lives exclusively in `ProjectProfile.json`.

### Fixed

- Audit log writer uses a dedicated lock object instead of locking on the class type.
- Declare `com.unity.test-framework` as a package dependency so the EditMode tests compile in projects that do not already have the Test Framework installed (previously the test assembly failed with `CS0246: NUnit not found` on import).

## [0.1.0] - 2026-12

### Added

- Fail-closed request/response core with per-project `ProjectProfile.json` (profile missing or invalid → all operations refused).
- Scene module: `pathStatus`, `dirtyStatus`, `createExclusive`, `saveTarget`, `openWithPolicy` with protected-scene guards and whitelisted `dirtyPolicy` handling.
- Asset module: `pathExists`, `createFolder`, `createMaterialExclusive`, `refresh`, `guidAndRefs`.
- Build Settings module: read, verified append (original entries preserved or restored), test-prefix-only removal.
- Compile diagnostics module with per-project SessionState namespacing.
- Test cleanup module limited to profile-configured test prefixes, test asset root and probe script.
- Append-only JSONL audit log with before/after editor state snapshots.
- File-based transport protocol (`ai_request.json` / `ai_response.json`) with menu entry points.
