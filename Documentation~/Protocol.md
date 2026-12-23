# Protocol

This document describes the file-based request/response protocol and the operation audit contract. Fields and operation names are the stable schemaVersion 1 compatibility contract; new fields are additive and optional.

## Request (`<workDir>/ai_request.json`)

```json
{"op":"ai.scene.dirtyStatus","requestId":"p0-01"}
```

Fields: `op, path, targetPath, empty, dirtyPolicy, additive, enabled, shader, r, g, b, a, text, requestId`.

## Response (`<workDir>/ai_response.json`)

```json
{"ok":true,"op":"ai.scene.dirtyStatus","code":"OK","message":"OK","requestId":"p0-01","data":{...}}
```

- `requestId` is omitted when the request did not supply one.
- `data` is `null` for failures that carry no structured detail.
- `ok` reports the operation result. The audit result is reported separately via the optional `auditWarning` field and never changes a real operation result.
- Structured failures may include an optional `data.errors` array of `{field, reason, suggestion}` objects (additive, schemaVersion 1 compatible). `PROFILE_INVALID` carries per-field entries with a fix suggestion; the top-level `message` summarizes the first error and `code` remains `PROFILE_INVALID`.
- `DISCARD_FAILED`: a dirty scene could not be actually discarded (for example additive-mode discard could not close the scene, or every loaded scene was dirty and closing all would leave none loaded). `discarded` is never reported unless the discard was verified.
- `ADAPTER_UNAVAILABLE`: the policy adapter failed to initialize, is unavailable after a domain reload, or threw while loading its profile. Fail-closed.
- `ADAPTER_INVALID`: the policy adapter returned a null/invalid result or its reported fields disagree with its profile. Fail-closed.
- `ADAPTER_SWITCH_DENIED`: adapter registration/clear was attempted while a request was executing.

## Triggering

The framework does not watch the filesystem. A request is executed only when the menu item `AI Production / Process Request` is invoked (directly or by an external orchestrator). There is no background service and no automatic request queue in this version.

## Operations

- `ai.scene.pathStatus`, `ai.scene.dirtyStatus`, `ai.scene.createExclusive`, `ai.scene.saveTarget`, `ai.scene.openWithPolicy`
- `ai.asset.pathExists`, `ai.asset.createFolder`, `ai.asset.createMaterialExclusive`, `ai.asset.refresh`, `ai.asset.guidAndRefs`
- `ai.buildsettings.read`, `ai.buildsettings.append`, `ai.buildsettings.removeTestPath`
- `ai.compile.status`
- `ai.test.cleanup`
- `ai.log.append`: read-only note operation; the request `text` is recorded in the audit `args` (escaped JSON string) in addition to the response echo.

### Status query (not an operation)

`AI Production / Status Summary` writes an `ai.status.summary` response. It is a read-only status/diagnostic query. It is not dispatched through the operation protocol and is not recorded in the operation audit log.

## Operation audit (`<logDir>/operations.jsonl`)

The audit log is a request-level operation audit. It is not a complete history of project file changes, it does not cover external MCP tools, editor scripts, file-system tools or manual editor edits, and it cannot prove who changed a file.

### Current release behavior (v0.2.0)

One JSON object per line per request: `time, requestId, op, args, ok, code, message, durationMs, stateBefore, stateAfter`. `stateBefore` / `stateAfter` capture loaded-scene dirty state and Build Settings entries, not file contents or hashes.

Audit writes are best-effort: an append failure is swallowed and the operation still proceeds.

### Two-phase audit contract (implemented)

The following contract is implemented for mutating operations.

- Mutating operations (`ai.scene.createExclusive`, `ai.scene.saveTarget`, `ai.scene.openWithPolicy`, `ai.asset.createFolder`, `ai.asset.createMaterialExclusive`, `ai.asset.refresh`, `ai.buildsettings.append`, `ai.buildsettings.removeTestPath`, `ai.test.cleanup`) record two lines per request: a `BEGIN` record before execution and an `END` record after execution. Both carry a `phase` field (`"BEGIN"` / `"END"`). The `BEGIN` record has `ok:false`, `code:"IN_PROGRESS"`; the `END` record carries the real result.
- Read-only operations keep a single line with no `phase` field.
- Existing fields and request identity are preserved on the records.
- `BEGIN` record persistence failure: the mutating operation is refused with `AUDIT_UNAVAILABLE` and never starts (`data: {"audit":"BEGIN_FAILED"}`). Fail-closed remains the default.
- `BEGIN` record success: the operation proceeds.
- `END` record failure: the response reports the real operation result plus an explicit `auditWarning`. The operation is never reported as failed because of an `END` audit failure, and callers must not blindly retry based on audit failure.
- Read-only operations are best-effort and return an explicit `auditWarning` when the audit record could not be persisted; the real result is unchanged.
- Reload-prone operations (`ai.asset.refresh`, `ai.test.cleanup`) persist `pending_operation.json` next to the log before execution and delete it on successful `END`. On the next editor load, an unresolved pending state is reconciled with an `END` record with `code:"INTERRUPTED"`, `auditStatus:"UNKNOWN"` and a message saying the result is unknown. Recovery never re-runs the operation, never deletes project files, never guesses a result, and does not log anything if the profile (and therefore the log path) cannot be determined. A corrupt pending file is reported honestly as an unreadable `INTERRUPTED` record. This reconciliation is covered by EditMode tests through the state-machine path; it is not a live domain-reload test.
- Line-by-line consumers that assume one line per request need to group by `requestId` and `phase`; `phase` is omitted on read-only records for compatibility.

## Diagnostics and baseline

- `ai.selfcheck`: read-only operation requiring a valid profile, covered by the normal operation audit (single line, no `phase`). Returns `profileValid`, `checks[{name, ok, detail}]`, `protectedScenesCount`, `allChecksOk`. Never repairs or writes project files.
- `AI Production / Self Check` menu: read-only diagnostics that also run when the profile is missing or invalid. In that case it writes only to the Unity Console (field/reason/suggestion) and does not write the response file or the operation audit log, and does not guess log or response paths.
- `ai.protectedBaseline.verify`: read-only baseline verification. Returns `BASELINE_MISSING` when no baseline exists.
- Baseline file: `ProjectSettings/AIProduction/ProtectedAssetBaseline.json`. Phase 1 covers `protectedScenes` only. The entry set `{path, sha256, size, lastWriteUtc}` records content fingerprints. Updates go through the explicit menu action `AI Production/Baseline/Update Protected Assets (Confirm)` with human confirmation and append a reviewable change record (`ProtectedAssetBaseline.changes.jsonl`). A hash demonstrates content difference only, not who changed a file. Drift is reported only; verification never modifies the baseline and never restores or blocks files.
