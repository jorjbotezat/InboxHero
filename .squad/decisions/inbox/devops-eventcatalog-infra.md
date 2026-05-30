# DevOps Decision — EventCatalog Infrastructure

## Context

InboxHero needs a reproducible EventCatalog scaffold under `docs/eventcatalog/` with CI that can validate static-site builds on every catalog change.

## Decision

- Keep the EventCatalog project as an isolated npm workspace at `docs/eventcatalog/`.
- Commit `package-lock.json` and use `npm ci` in CI for deterministic installs.
- Build with `npm run build`, which emits the static site into `docs/eventcatalog/dist`.
- Use `.github/workflows/eventcatalog.yml` on pushes to `main` for `docs/eventcatalog/**` changes.
- Upload the generated `dist` directory as a GitHub Pages artifact so deployment wiring can be added later without changing the build contract.

## Rationale

This keeps EventCatalog tooling decoupled from the .NET solution while still versioning the documentation source beside the codebase. A dedicated workflow gives fast feedback on catalog changes and establishes a stable artifact path for future Pages deployment.
