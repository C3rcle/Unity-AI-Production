# Protocol

## Request (`<workDir>/ai_request.json`)

```json
{"op":"ai.scene.dirtyStatus","requestId":"p0-01"}
```

Fields: `op, path, targetPath, empty, dirtyPolicy, additive, enabled, shader, r, g, b, a, text, requestId`.

## Response (`<workDir>/ai_response.json`)

```json
{"ok":true,"op":"ai.scene.dirtyStatus","code":"OK","message":"OK","requestId":"p0-01","data":{...}}
```

## Operations

- `ai.scene.pathStatus`, `ai.scene.dirtyStatus`, `ai.scene.createExclusive`, `ai.scene.saveTarget`, `ai.scene.openWithPolicy`
- `ai.asset.pathExists`, `ai.asset.createFolder`, `ai.asset.createMaterialExclusive`, `ai.asset.refresh`, `ai.asset.guidAndRefs`
- `ai.buildsettings.read`, `ai.buildsettings.append`, `ai.buildsettings.removeTestPath`
- `ai.compile.status`
- `ai.test.cleanup`
- `ai.log.append`

## Log (`<logDir>/operations.jsonl`)

One JSON object per line: `time, requestId, op, args, ok, code, message, durationMs, stateBefore, stateAfter`.
