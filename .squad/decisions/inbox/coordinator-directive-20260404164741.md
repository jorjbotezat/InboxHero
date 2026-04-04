# Directive: Backend agents must use IOptions<T> over IConfiguration

**Captured:** 2026-04-04
**Source:** jorjbotezat

## Decision

Backend Engineering Agent must always prefer the `IOptions<T>` / `IOptionsMonitor<T>` pattern
over injecting raw `IConfiguration` when accessing configuration values in application code.

## Rules

- Create a strongly-typed options class (e.g., `MyFeatureOptions`) for every configuration section
- Bind via `services.AddOptions<T>().BindConfiguration("Section").ValidateDataAnnotations().ValidateOnStart()`
- Inject `IOptions<T>` (or `IOptionsMonitor<T>` for reload support) — never `IConfiguration`
- Add `[Required]` attributes to mandatory properties so misconfiguration fails at startup
- Use a `SectionName` constant on the options class to avoid magic strings

## Rationale

Strongly-typed options provide fail-fast startup validation, IntelliSense support,
and are easier to mock in unit tests compared to raw IConfiguration.
