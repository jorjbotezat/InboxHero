---
name: "csharp-editorconfig-build-alignment"
description: "Align C# .editorconfig enforcement with Directory.Build.props so Roslyn analyzers do not break builds unexpectedly."
domain: "dotnet-tooling"
confidence: "high"
source: "earned"
---

## Context
Use this when a .NET repo enforces code style during build with `TreatWarningsAsErrors=true` and `EnforceCodeStyleInBuild=true`. In that setup, `.editorconfig` settings are part of the build contract and must be reviewed together with shared MSBuild properties.

## Patterns
- Check `.editorconfig` and `Directory.Build.props` together before changing C# analyzer severities.
- If `GenerateDocumentationFile=false`, keep `IDE0005` out of build (`severity = none`) to avoid Roslyn compiler failures tied to unused-using analysis.
- Avoid enforcing overlapping naming rules unless the repository already follows the target convention consistently. For private/internal static fields, prefer a specific opt-out rule with `severity = none` over inventing a new prefix such as `s_`.
- For generated EF Core artifacts, prefer a folder-scoped EditorConfig override such as `[**/Migrations/**.cs]` with `generated_code = true` instead of broad per-rule suppressions.
- Validate with focused `dotnet build` commands against a representative project instead of immediately rebuilding the whole solution.

## Examples
- `C:\Users\super\repos\InboxHero\.editorconfig` disables `IDE0005` because `C:\Users\super\repos\InboxHero\Directory.Build.props` sets `GenerateDocumentationFile=false`.
- `C:\Users\super\repos\InboxHero\.editorconfig` uses a private/internal static-field opt-out rule (`severity = none`) to override the broader private/internal field rule without forcing an inconsistent `s_` prefix.
- `C:\Users\super\repos\InboxHero\.editorconfig` uses `[**/Migrations/**.cs]` plus `generated_code = true` so files in service `Infrastructure\Migrations\` folders inherit analyzer suppression without affecting normal C# sources.

## Anti-Patterns
- Enabling build-time style diagnostics without checking whether shared MSBuild settings support them.
- Treating naming rules as harmless preferences in a repo where warnings are errors.
- Introducing new static-field conventions in `.editorconfig` when the source tree has not been migrated to match them.
- Disabling analyzers repo-wide or by large diagnostic lists when the real requirement is “generated files under a specific folder should opt out.”
