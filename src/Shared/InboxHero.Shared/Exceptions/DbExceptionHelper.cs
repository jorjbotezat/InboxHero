using Microsoft.EntityFrameworkCore;

namespace InboxHero.Shared.Exceptions;

/// <summary>
/// Helper class for handling database exceptions
/// </summary>
public static class DbExceptionHelper
{
    /// <summary>
    /// Converts database exceptions to domain exceptions
    /// </summary>
    public static Exception HandleDbUpdateException(DbUpdateException exception)
    {
        // Check for unique constraint violations
        var innerMessage = exception.InnerException?.Message ?? string.Empty;

        // Check for SQL Server unique constraint violation
        if (innerMessage.Contains("unique", StringComparison.OrdinalIgnoreCase) ||
            innerMessage.Contains("duplicate", StringComparison.OrdinalIgnoreCase) ||
            innerMessage.Contains("2627") || // SQL Server unique constraint violation
            innerMessage.Contains("2601"))   // SQL Server duplicated key
        {
            return new ConflictException(
                "A record with this value already exists.",
                exception);
        }

        // Check for foreign key violation
        if (innerMessage.Contains("foreign key", StringComparison.OrdinalIgnoreCase) ||
            innerMessage.Contains("547")) // SQL Server FK violation
        {
            return new BadRequestException(
                "The operation violates referential integrity constraints.",
                exception);
        }

        // Check for Cosmos DB conflicts
        if (innerMessage.Contains("Conflict", StringComparison.OrdinalIgnoreCase) ||
            innerMessage.Contains("409"))
        {
            return new ConflictException(
                "A conflict occurred while saving the data.",
                exception);
        }

        // Check for concurrency conflicts
        if (exception is DbUpdateConcurrencyException)
        {
            return new ConflictException(
                "The record has been modified by another user. Please refresh and try again.",
                exception);
        }

        // Return generic bad request for other DB errors
        return new BadRequestException(
            "An error occurred while saving the data.",
            exception);
    }

    /// <summary>
    /// Safely executes a database operation and converts exceptions
    /// </summary>
    public static async Task<T> ExecuteSafelyAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            return await operation();
        }
        catch (DbUpdateException ex)
        {
            throw HandleDbUpdateException(ex);
        }
    }

    /// <summary>
    /// Safely executes a database operation and converts exceptions
    /// </summary>
    public static async Task ExecuteSafelyAsync(Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (DbUpdateException ex)
        {
            throw HandleDbUpdateException(ex);
        }
    }
}
