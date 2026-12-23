# Changelog

All notable changes to this package are documented in this file. The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [0.2.0] - 2026-12

### Added

- Compatibility notice: the framework is explicitly adapted for the CodeWhale agent workflow; other agents are not guaranteed to be supported (see LICENSE and README).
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
