# Release v0.3.0 — Unity AI Production Framework

## Summary

Security, audit reliability, diagnostics and protected-asset baseline improvements. SchemaVersion 1 remains compatible; new fields and response codes are additive.

## Changelog

See [CHANGELOG.md](../CHANGELOG.md) for the full 0.3.0 entry. Highlights:

- Trusted host adapter registration via `PolicyRegistry.RegisterAdapter` / `ClearAdapter`, unified through `ProjectPaths.Default` and `PolicyGate`; default remains `JsonProjectProfileAdapter`.
- Structured `ProjectProfile` validation errors (`field`, `reason`, `suggestion`) and fail-closed adapter validation (`ADAPTER_UNAVAILABLE`, `ADAPTER_INVALID`, `ADAPTER_SWITCH_DENIED`).
- Two-phase `BEGIN` / `END` operation audit with durable BEGIN (fail-closed), `auditWarning` on END failure, and `pending_operation.json` reconciliation (`INTERRUPTED` / `UNKNOWN`) without re-running operations.
- `ai.selfcheck` and console-only Self Check menu; `ai.protectedBaseline.verify` and confirmed baseline update menu.
- Build Settings refuses protected scenes; cleanup scope and final-target guards.
- Fixed `ai.log.append` text persistence and additive `dirtyPolicy=discard` verification.
- Documentation clarifies the security boundary, audit scope and agent-agnostic integration.

## Known limitations

- **Real Unity Domain Reload recovery has not been manually verified end-to-end.** It is covered by state-machine EditMode tests only (simulated reload via test seam).
- **Real additive/discard scene flow has not been manually verified in a live Unity scene.** The logic is covered by EditMode tests; run a live scene check before relying on it.
- Operation audit covers only requests dispatched through the framework. External MCP tools, other editor scripts, file-system tools, version control and manual editor edits are outside the framework's control and audit scope. It is not a complete project file-change history.
- Protected-scene and protected-path protection is enforced inside framework execution paths only; it is not OS-level or file-system-level enforcement.
- Protected Asset Baseline hashes prove content difference only, not who changed a file; drift is reported only and never auto-restored or blocked.
- Custom adapters are not persisted across a full Unity Editor restart. After a domain reload the host must re-register or the framework fails closed (`ADAPTER_UNAVAILABLE`) until it does. One adapter per editor domain; registration is C# host code only (request JSON, assets, MCP parameters and menu input cannot register or switch it).
- EditMode test suite: 105 tests (76 existing + 29 new PolicyRegistry tests). Test execution was performed in Unity Editor; it does not by itself prove all runtime/editor scenarios.
