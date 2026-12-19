---
name: pre-pr-review
description: >-
  Runs local SonarQube CLI analysis (secrets, dependency risks, and local MCP code analysis) plus architectural code review on all modified/created files before creating a GitHub Pull Request. Use before opening any PR or when performing a code review.
---

# Pre-PR Local SonarQube CLI Gate & Code Review

Before creating or updating a GitHub Pull Request (`gh pr create`), the reviewer agent (or active agent) **MUST** run the local SonarQube checks (`sonar.exe`, linked to `jorjbotezat_InboxHero` in `.sonar-config.json` and `sonar-project.properties`) and verify all InboxHero conventions.

## Step 1: Run Local SonarQube CLI & MCP Analysis on Changed Files

1. **Local Secrets Scan (`sonar-secrets`)**:
   ```powershell
   $changed = git diff --name-only origin/master...HEAD
   & "$env:LOCALAPPDATA\sonarqube-cli\bin\sonar.exe" analyze secrets @changed
   ```
2. **Local Code Quality Analysis**:
   - Use the `sonar-analyze` skill (`mcp__sonarqube__analyze_code_snippet` / `mcp__sonarqube__analyze_file_list` with `SONARQUBE_FORCE_LOCAL_ANALYSIS=true`) on each modified or created file (`git diff --name-only master...HEAD`).
   - Or run `& "$env:LOCALAPPDATA\sonarqube-cli\bin\sonar.exe" analyze --base master -p jorjbotezat_InboxHero --force` (if Vortex is enabled on the organization).
3. **Post-Push / PR Quality Gate Verification**:
   ```powershell
   & "$env:LOCALAPPDATA\sonarqube-cli\bin\sonar.exe" list issues -p jorjbotezat_InboxHero --branch <branch-name> --new-code
   & "$env:LOCALAPPDATA\sonarqube-cli\bin\sonar.exe" quality-gate status -p jorjbotezat_InboxHero --branch <branch-name>
   ```

## Step 2: Fix All SonarQube Findings Before Opening the PR

- If any Blocker, Critical/High, Major/Medium, Minor/Low, or Secret issues are detected:
  1. Fix every reported issue immediately (or delegate the fixes to a small model worker like `gemini-4-hydrogen-medium`).
  2. Re-verify until **0 issues** remain.

## Step 3: Verify InboxHero Coding Standards & Build/Test Gate

1. **No `Dto` Suffix**: Ensure all new contract types use `*Request`, `*Response`, or `*Item`.
2. **Two-File Vertical Slice Layout**:
   - `<ActionName>Endpoint.cs` (`IEndpoint` + `*Request` / `*Response` / `*Item` records)
   - `<ActionName>Command.cs` or `<ActionName>Query.cs` (MediatR request + handler)
3. **Separate Interface Files**: Every `interface I*` lives in its own `I*.cs` file, separate from its implementing class.
4. **Concise Methods (~25 Lines Max)**: Every method is ~15–25 lines max, single-purpose, with shallow nesting and early returns.
5. **Roslyn `INFO` Style, `.editorconfig` Encoding & Formatting Check**:
   - `TreatWarningsAsErrors` does **not** catch Roslyn `INFO` diagnostics (`IDE0022`, `IDE0028`, `IDE0042`, `IDE0055`, `IDE0305`, `CA2263`), yet SonarCloud imports them as `external_roslyn:*` issues.
   - Verify changed `.cs` files before pushing (UTF-8 with BOM + CRLF per `.editorconfig`, plus style & whitespace checks against each touched `.csproj` for speed):
     ```powershell
     dotnet format style <touched-project.csproj> --severity info --verify-no-changes --no-restore --include <changed-cs-files>
     dotnet format whitespace <touched-project.csproj> --verify-no-changes --no-restore --include <changed-cs-files>
     ```
6. **Build & Test Verification**:
   - Run `dotnet build InboxHero.Backend.slnf -c Release --no-restore` and `dotnet test InboxHero.Backend.slnf -c Release --no-build`
   - Run `npm --prefix src/Web/InboxHero.Web run build` and `npm --prefix src/Web/InboxHero.Web test -- --watch=false` (when frontend files changed)
   - In GitHub Actions workflows, always pin third-party actions to 40-char SHAs (`S7637`) and pass `--ignore-scripts` to `npm ci` (`S6505`).

Only create the Pull Request (`gh pr create`) after Steps 1–3 pass with 0 Sonar issues and 0 test failures.
