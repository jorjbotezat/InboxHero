---
name: inboxhero-testing
description: >-
  Enforces InboxHero .NET testing standards using xUnit, FluentAssertions, and NSubstitute
  (`Substitute.For<IInterface>()`, `NullLogger<T>.Instance` for non-public generic types),
  Release builds/tests against `InboxHero.Backend.slnf`, OpenCover coverage collection, and
  SonarCloud `new_coverage >= 80%` quality gate compliance. Use whenever writing, updating,
  or running backend tests.
---

# InboxHero Testing Standards

Follow these conventions whenever writing, refactoring, or running tests across `tests/`.

## 1. Test Stack & Conventions

- **Frameworks**: **xUnit** + **FluentAssertions** + **NSubstitute** (`Substitute.For<IInterface>()`). **Never use Moq.**
- **Project Layout**:
  - Service unit tests: `tests/Services/InboxHero.<Service>.Tests`
  - Shared library tests: `tests/Shared/InboxHero.Shared.Tests`
  - Aspire AppHost model tests (Docker-free via `Aspire.Hosting.Testing`): `tests/Aspire/InboxHero.AppHost.Tests`
- **Naming**: `MethodName_Scenario_ExpectedBehavior` (e.g., `Handle_InvalidTenantId_ThrowsForbiddenException`).
- **Structure**: Arrange-Act-Assert, one behavior per test, deterministic (no reliance on wall-clock sleeps or external infrastructure in unit tests — use `TaskCompletionSource` gates instead of `Task.Delay` when synchronizing background tasks).
- **Loggers & Non-Public Generic Types**: Use `NullLogger<T>.Instance` instead of `Substitute.For<ILogger<T>>()`. Castle DynamicProxy cannot proxy `ILogger<T>` when `T` is `internal` or non-public, and `NullLogger<T>.Instance` avoids unnecessary proxy allocation.
- **Global Usings & Roslyn Analyzer Hygiene (Zero SonarCloud `INFO` Issues)**:
  - Put common test imports (`FluentAssertions`, `NSubstitute`, `Xunit`, etc.) in each test project's `GlobalUsings.cs` (UTF-8 with BOM, CRLF, `System.*` first).
  - Avoid `CA1861` (hoist constant arrays into `private static readonly string[]` fields), `CA1869` (cache `JsonSerializerOptions` in `private static readonly`), `CA1859` (return concrete `private sealed` test doubles from private helpers), `CA2012` (`SubstituteExtensions.Returns(mock.MethodAsync(...), new ValueTask<T>(value))`), and `CA2263` (prefer generic `Should().Be<ExpectedType>()` over `Should().Be(typeof(ExpectedType))`).
  - Avoid Roslyn `INFO` diagnostics that pass `dotnet build` but appear on SonarCloud: `IDE0022` (use `=>` expression bodies for single-statement test methods and helpers), `IDE0028` / `IDE0305` (use `[]` and `[.. query]` instead of `new Dictionary<...>()` / `.ToArray()` / `.ToList()`), `IDE0042` (deconstruct tuple variables: `var (_, doc) = ...`), and `IDE0055` (run `dotnet format` before opening a PR).
  - In Azure Functions test projects (`InboxHero.AzureFunctions.Tests`), suppress cross-assembly `DURABLE2003` via `<NoWarn>$(NoWarn);DURABLE2003</NoWarn>`.
- **xUnit v3 (`xunit.v3.mtp-off`)**: Test projects target xUnit v3 with `<OutputType>Exe</OutputType>` and `xunit.v3.mtp-off` so `dotnet test --collect:"XPlat Code Coverage;Format=opencover"` continues to emit `coverage.opencover.xml` for SonarCloud. Pass `TestContext.Current.CancellationToken` to EF Core / async calls in tests.
- **Actor Tests**: For Akka.NET actors, follow the `akka-testing-patterns` skill (`Akka.TestKit` / `Akka.Hosting.TestKit`).
- **Frontend Tests**: For Angular components/services, follow the `angular-frontend` skill (Vitest via `@angular/build:unit-test`).

```csharp
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

public sealed class CreateContactCommandHandlerTests
{
    [Fact]
    public async Task Handle_ValidCommand_PersistsContactAndReturnsId()
    {
        // Arrange
        var publisher = Substitute.For<IContactEventPublisher>();
        var handler = new CreateContactCommandHandler(publisher, NullLogger<CreateContactCommandHandler>.Instance);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Id.Should().NotBeEmpty();
        await publisher.Received(1).PublishAsync(Arg.Any<ContactCreatedEvent>(), Arg.Any<CancellationToken>());
    }
}
```

---

## 2. Building & Running Tests (`InboxHero.Backend.slnf`)

Always build and test against `InboxHero.Backend.slnf` in `-c Release` (matching `.github/workflows/sonarcloud.yml`). To avoid `AZFW0108` from `Azure.Functions.Sdk`, restore the solution filter first, then explicitly restore both Azure Functions projects before building with `--no-restore`:

```powershell
dotnet restore InboxHero.Backend.slnf
dotnet restore src/Services/InboxHero.AzureFunctions/InboxHero.AzureFunctions.csproj
dotnet build InboxHero.Backend.slnf -c Release --no-restore
dotnet test InboxHero.Backend.slnf -c Release --no-build --collect:"XPlat Code Coverage;Format=opencover"
```

For fast inner-loop runs on a single test project:

```powershell
dotnet test tests/Shared/InboxHero.Shared.Tests/InboxHero.Shared.Tests.csproj -c Release
```

---

## 3. Code Coverage & SonarCloud Quality Gate (`>= 80%`)

- SonarCloud enforces **`new_coverage >= 80%`** on every Pull Request using OpenCover reports (`**/coverage.opencover.xml`, configured in `.github/workflows/sonarcloud.yml`).
- **Every newly created or extracted helper, middleware, validator, handler, or shared abstraction** in `src/` must have accompanying unit tests covering both happy paths and edge/error branches.
- Do not lower or bypass coverage exclusions to pass the gate; write focused unit tests for the new code instead.
- Before opening a PR, run the full Release test suite (and `npm --prefix src/Web/InboxHero.Web run build` if frontend files changed) and complete the `pre-pr-review` SonarQube checks.
