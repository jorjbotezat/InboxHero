---
name: csharp-coding-standards
description: Write modern, high-performance C# code in InboxHero using records, pattern matching, value objects, async/await, Span<T>/Memory<T>, and clean composition with concise ~25-line methods and separate interface files.
---

# Modern C# Coding Standards (.NET 11 & C# 15)

## When to Use This Skill

Use this skill when:
- Writing new C# 15 / .NET 11 (`net11.0`) code or refactoring existing code in InboxHero
- Designing public APIs for libraries or services
- Optimizing performance-critical code paths
- Implementing domain models with strong typing
- Building async/await-heavy applications
- Working with binary data, buffers, or high-throughput scenarios

## Reference Files

- [value-objects-and-patterns.md](value-objects-and-patterns.md): Full value object examples and pattern matching code
- [performance-and-api-design.md](performance-and-api-design.md): Span<T>/Memory<T> examples and API design principles
- [composition-and-error-handling.md](composition-and-error-handling.md): Composition over inheritance, Result type, testing patterns
- [anti-patterns-and-reflection.md](anti-patterns-and-reflection.md): Reflection avoidance and common anti-patterns

## Core Principles

1. **Target .NET 11 (`net11.0`) & C# 15** - Use C# 15 features such as collection expression arguments (`[with(capacity: n), ..items]`, `HashSet<string> set = [with(StringComparer.OrdinalIgnoreCase)];`), `union` types, and `closed` hierarchies (see the `csharp-15` skill).
2. **Concise Methods (~25 Lines Max)** - Keep methods focused (~15–25 lines), single-purpose, with shallow nesting and early returns.
3. **Separate Interface & Implementation Files** - Always place `interface I*` in its own `I*.cs` file, separate from its implementing class.
4. **No `Dto` Suffix** - Use `*Request`, `*Response`, and `*Item` for contract records (never `*Dto`).
5. **Immutability by Default** - Use `sealed record` types and `init`-only properties.
6. **Type Safety** - Leverage nullable reference types and value objects (`readonly record struct`).
7. **Modern Pattern Matching** - Use `switch` expressions and list/property patterns extensively.
8. **Async Everywhere** - Prefer async APIs (`runtime-async=on` in .NET 11) with proper `CancellationToken` support.
9. **Zero-Allocation Patterns** - Use `Span<T>` and `Memory<T>` for performance-critical code.
10. **Composition Over Inheritance** - Avoid abstract base classes, prefer composition.

---

## Language Patterns

### Records for Immutable Data

Use `sealed record` types for requests, responses, items, messages, events, and domain entities.

```csharp
// Simple immutable response record (no Dto suffix)
public sealed record CustomerResponse(string Id, string Name, string Email);

// Record with validation in constructor
public record EmailAddress
{
    public string Value { get; init; }

    public EmailAddress(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || !value.Contains('@'))
            throw new ArgumentException("Invalid email address", nameof(value));

        Value = value;
    }
}

// Records with collections - use IReadOnlyList
public record ShoppingCart(
    string CartId,
    string CustomerId,
    IReadOnlyList<CartItem> Items
)
{
    public decimal Total => Items.Sum(item => item.Price * item.Quantity);
}
```

**When to use `record class` vs `record struct`:**
- `record class` (default): Reference types, use for entities, aggregates, DTOs with multiple properties
- `record struct`: Value types, use for value objects (see next section)

### Value Objects as readonly record struct

Value objects should **always be `readonly record struct`** for performance and value semantics. Use explicit conversions, never implicit operators.

```csharp
public readonly record struct OrderId(string Value)
{
    public OrderId(string value) : this(
        !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new ArgumentException("OrderId cannot be empty", nameof(value)))
    { }
    public override string ToString() => Value;
}

public readonly record struct Money(decimal Amount, string Currency);
public readonly record struct CustomerId(Guid Value)
{
    public static CustomerId New() => new(Guid.NewGuid());
}
```

See [value-objects-and-patterns.md](value-objects-and-patterns.md) for complete examples including multi-value objects, factory patterns, and the no-implicit-conversion rule.

### Pattern Matching (C# 8-12)

Use switch expressions, property patterns, relational patterns, and list patterns for cleaner code.

```csharp
public decimal CalculateDiscount(Order order) => order switch
{
    { Total: > 1000m } => order.Total * 0.15m,
    { Total: > 500m } => order.Total * 0.10m,
    { Total: > 100m } => order.Total * 0.05m,
    _ => 0m
};
```

See [value-objects-and-patterns.md](value-objects-and-patterns.md) for full pattern matching examples.

---

### Nullable Reference Types (C# 8+)

Enable nullable reference types in your project and handle nulls explicitly.

```csharp
// In .csproj
<PropertyGroup>
    <Nullable>enable</Nullable>
</PropertyGroup>

// Explicit nullability
public string? FindUserName(string userId)
{
    var user = _repository.Find(userId);
    return user?.Name;
}

// Pattern matching with null checks
public decimal GetDiscount(Customer? customer) => customer switch
{
    null => 0m,
    { IsVip: true } => 0.20m,
    { OrderCount: > 10 } => 0.10m,
    _ => 0.05m
};

// Guard clauses with ArgumentNullException.ThrowIfNull (.NET 11 / C# 15)
public void ProcessOrder(Order? order)
{
    ArgumentNullException.ThrowIfNull(order);
    // order is now non-nullable in this scope
    Console.WriteLine(order.Id);
}
```

---

## Composition Over Inheritance

**Avoid abstract base classes.** Use interfaces + composition. Use static helpers for shared logic. Use records with factory methods for variants.

See [composition-and-error-handling.md](composition-and-error-handling.md) for full examples.

---

## Performance Patterns

### Async/Await Best Practices

```csharp
// Async all the way - always accept CancellationToken
public async Task<Order> GetOrderAsync(string orderId, CancellationToken cancellationToken)
{
    var order = await _repository.GetAsync(orderId, cancellationToken);
    return order;
}

// ValueTask for frequently-called, often-synchronous methods
public ValueTask<Order?> GetCachedOrderAsync(string orderId, CancellationToken cancellationToken)
{
    if (_cache.TryGetValue(orderId, out var order))
        return ValueTask.FromResult<Order?>(order);
    return GetFromDatabaseAsync(orderId, cancellationToken);
}

// IAsyncEnumerable for streaming
public async IAsyncEnumerable<Order> StreamOrdersAsync(
    string customerId,
    [EnumeratorCancellation] CancellationToken cancellationToken = default)
{
    await foreach (var order in _repository.StreamAllAsync(cancellationToken))
    {
        if (order.CustomerId == customerId)
            yield return order;
    }
}
```

**Key rules:**
- Always accept `CancellationToken` with `= default`
- Use `ConfigureAwait(false)` in library code
- Never block on async code (no `.Result` or `.Wait()`)
- Use linked CancellationTokenSource for timeouts

### Span<T> and Memory<T>

Use `Span<T>` for synchronous zero-allocation operations, `Memory<T>` for async, and `ArrayPool<T>` for large temporary buffers.

See [performance-and-api-design.md](performance-and-api-design.md) for complete Span/Memory examples and the API design section.

---

## Error Handling: Result Type

For expected errors, use `Result<T, TError>` instead of exceptions. Use exceptions only for unexpected/system errors.

See [composition-and-error-handling.md](composition-and-error-handling.md) for the full Result type implementation and usage examples.

---

## Avoid Reflection-Based Metaprogramming

**Banned:** AutoMapper, Mapster, ExpressMapper. Use explicit mapping extension methods instead. Use `UnsafeAccessorAttribute` (.NET 11) when you genuinely need private member access.

See [anti-patterns-and-reflection.md](anti-patterns-and-reflection.md) for full guidance.

---

## Code Organization

```csharp
// File: Domain/Orders/Order.cs

namespace MyApp.Domain.Orders;

// 1. Primary domain type
public record Order(
    OrderId Id,
    CustomerId CustomerId,
    Money Total,
    OrderStatus Status,
    IReadOnlyList<OrderItem> Items
)
{
    public bool IsCompleted => Status is OrderStatus.Completed;

    public Result<Order, OrderError> AddItem(OrderItem item)
    {
        if (Status is not OrderStatus.Draft)
            return Result<Order, OrderError>.Failure(
                new OrderError("ORDER_NOT_DRAFT", "Can only add items to draft orders"));

        var newItems = Items.Append(item).ToList();
        var newTotal = new Money(
            Items.Sum(i => i.Total.Amount) + item.Total.Amount,
            Total.Currency);

        return Result<Order, OrderError>.Success(
            this with { Items = newItems, Total = newTotal });
    }
}

// 2. Enums for state
public enum OrderStatus { Draft, Submitted, Processing, Completed, Cancelled }

// 3. Related types
public record OrderItem(ProductId ProductId, Quantity Quantity, Money UnitPrice)
{
    public Money Total => new(UnitPrice.Amount * Quantity.Value, UnitPrice.Currency);
}

// 4. Value objects
public readonly record struct OrderId(Guid Value)
{
    public static OrderId New() => new(Guid.NewGuid());
}

// 5. Errors
public readonly record struct OrderError(string Code, string Message);
```

---

## Best Practices Summary

### DO's
- Use `record` for DTOs, messages, and domain entities
- Use `readonly record struct` for value objects
- Leverage pattern matching with `switch` expressions
- Enable and respect nullable reference types
- Use async/await for all I/O operations
- Accept `CancellationToken` in all async methods
- Use `Span<T>` and `Memory<T>` for high-performance scenarios
- Accept abstractions (`IEnumerable<T>`, `IReadOnlyList<T>`)
- Use `Result<T, TError>` for expected errors
- Pool buffers with `ArrayPool<T>` for large allocations
- Prefer composition over inheritance

### DON'Ts
- Don't use mutable classes when records work
- Don't use classes for value objects (use `readonly record struct`)
- Don't create deep inheritance hierarchies
- Don't ignore nullable reference type warnings
- Don't block on async code (`.Result`, `.Wait()`)
- Don't use `byte[]` when `Span<byte>` suffices
- Don't forget `CancellationToken` parameters
- Don't return mutable collections from APIs
- Don't throw exceptions for expected business errors
- Don't allocate large arrays repeatedly (use `ArrayPool`)

### Roslyn & SonarCloud Maintainability Rules (Zero-Warnings Standard)
- **Global Usings First**: Place standard namespace imports in each project's `GlobalUsings.cs` (grouped and sorted cleanly) rather than repeating file-level `using` directives.
- **Concrete Types in Private/Internal Signatures (`CA1859`)**: Keep public APIs on interfaces (`IReadOnlyList<T>`, `IResult`), but use concrete types (`Dictionary<TKey, TValue>`, `List<T>`, `string?[]`, `ServerSentEventsResult<T>`) for `private` fields, parameters, and return types.
- **Structured Logging Templates (`CA2254`)**: Always pass constant message templates with named placeholders (`logger.LogError("Failed: {ErrorMessage}", error)`) — never pass pre-interpolated string variables to `LogInformation`/`LogWarning`/`LogError`.
- **Cache `JsonSerializerOptions` (`CA1869`) & Constant Arrays (`CA1861`)**: Hoist `JsonSerializerOptions` and constant `string[]` arguments into `private static readonly` fields.
- **Durable Functions Input Parameters (`DURABLE0009`)**: Bind orchestration input as a typed parameter on the `[OrchestrationTrigger]` method (`string? requestedTenantId`) instead of calling `context.GetInput<T>()`.
- **Modern Style, Roslyn `INFO` Rules & Formatting (`IDE0055`, `IDE0022`, `IDE0028`, `IDE0042`, `IDE0270`, `IDE0300`–`IDE0305`, `CA1852`, `CA2263`)**:
  > Note: `TreatWarningsAsErrors` does **not** fail `dotnet build` on Roslyn `suggestion`/`INFO` diagnostics, but SonarCloud imports them as `external_roslyn:*` issues and fails our 0-open-issues PR gate. Always enforce them explicitly:
  - **`IDE0022`**: Use expression bodies (`=>`) for all single-expression methods (if a `#pragma warning disable/restore` is needed, place it *outside* the method signature/expression instead of wrapping a single `return` in a block body).
  - **`IDE0305` & `IDE0028`**: Prefer collection expressions (`[]`, `[.. query]`) over `.ToArray()`, `.ToList()`, `new List<T>()`, or `new Dictionary<K, V>()`.
  - **`IDE0042`**: Deconstruct tuple variables (`var (_, doc) = ...`) rather than storing a tuple variable and accessing `.Item1` / named fields repeatedly.
  - **`IDE0055` & `.editorconfig`**: Every `.cs` file must be saved as **UTF-8 with BOM** and **CRLF** (`\r\n`), with `GlobalUsings.cs` sorted (`System.*` first) and separated by blank lines.
  - **`IDE0270`, `CA1852`, `CA2263`**: Prefer `?? throw` null checks, `sealed` on internal/leaf classes, and generic overloads (`Be<T>()`) over `typeof(T)`.

See [anti-patterns-and-reflection.md](anti-patterns-and-reflection.md) for detailed anti-pattern examples.

---

## Additional Resources

- **C# Language Specification**: https://learn.microsoft.com/en-us/dotnet/csharp/
- **Pattern Matching**: https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/functional/pattern-matching
- **Span<T> and Memory<T>**: https://learn.microsoft.com/en-us/dotnet/standard/memory-and-spans/
- **Async Best Practices**: https://learn.microsoft.com/en-us/archive/msdn-magazine/2013/march/async-await-best-practices-in-asynchronous-programming
- **.NET Performance Tips**: https://learn.microsoft.com/en-us/dotnet/framework/performance/
