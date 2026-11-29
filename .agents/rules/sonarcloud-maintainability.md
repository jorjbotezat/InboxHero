---
trigger: always_on
---

# SonarCloud Maintainability & Zero-Warnings Rule

Every Pull Request in InboxHero MUST resolve **ALL** SonarCloud findings before merge — including **INFO**, **Maintainability**, **Roslyn (`IDE*`, `CA*`)**, **TypeScript**, and **GitHub Actions** comments and warnings — not only Quality Gate blockers.

## Mandatory Quality Targets
- **0 open SonarCloud issues/warnings** on the PR (across all severities: `BLOCKER`, `CRITICAL`, `MAJOR`, `MINOR`, and `INFO`).
- **Maintainability Rating**: **A**
- **New Duplicated Lines**: **0.0%**
- **New Code Coverage**: **`>= 80%`**
- **Build Warnings**: **0 warnings, 0 errors** in `Release` (`dotnet build InboxHero.Backend.slnf -c Release --no-restore`).

## Verification Command
After pushing a PR branch and waiting for SonarCloud analysis to finish, query all unresolved issues on the PR via the local SonarQube CLI:

```powershell
& "$env:LOCALAPPDATA\sonarqube-cli\bin\sonar.exe" api get "/api/issues/search?componentKeys=jorjbotezat_InboxHero&pullRequest=<PR>&resolved=false&ps=100"
```

Resolve every reported issue (including `external_roslyn:IDE*`, `external_roslyn:CA*`, `csharpsquid:*`, `typescript:*`, and `githubactions:*`), push the fixes, and re-verify `"total": 0` before merging.

## Code & Maintainability Standards
- **Concise Methods**: Target `<= 25` lines per method (strict `<= 50` line hard limit via Sonar `S138`).
- **Low Cognitive Complexity**: Keep cognitive complexity well below Sonar `S3776` limits using early returns, shallow nesting, and focused single-responsibility helpers.
- **Zero Duplication**: Reuse shared abstractions in `InboxHero.Shared` and `src/Web/InboxHero.Web/src/app/shared/` rather than duplicating logic across services or components.
- **Modern Idioms**: Follow modern C# 15 / .NET 11 idioms (collection expressions `[]`, simplified collection initialization `IDE0028`, cached `JsonSerializerOptions` `CA1869`, `ReadOnlyMemory<byte>` overloads `CA1835`, range syntax `IDE0057`, grouped `using` directives `IDE0055`) and Angular 21 standalone/signals idioms (`void` on intentionally unawaited Promises `typescript:S9383`).
