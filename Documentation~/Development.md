# Development

- Namespace: `Codewhale.AIProduction` (assembly `Codewhale.AIProduction.Editor`, Editor-only).
- `IProjectAdapter` is the only seam for project-specific behaviour; modules must not hardcode scene paths, prefixes or directories.
- `UnityVersionAdapter` holds version-sensitive API usage.
- Protocol DTO field names, operation names, response shape and log fields are a stable schemaVersion 1 compatibility contract.
- Keep the package free of project identifiers; project data lives only in `ProjectProfile.json`.
- After code edits, run EditMode tests (`Tests/Editor/`) and check the Unity console for errors.
