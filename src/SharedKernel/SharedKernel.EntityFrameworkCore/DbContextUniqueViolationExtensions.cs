using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using SharedKernel.BuildingBlocks;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>Saves changes and reports key and unique-index violations by application rule, and optionally concurrency conflicts.</summary>
public static class DbContextUniqueViolationExtensions
{
    /// <summary>
    /// Saves all changes. A violation of a key or unique index tagged with <c>HasUniqueRule</c> becomes a
    /// <see cref="UniqueConstraintViolationException"/> carrying the rule; every other failure, including violations of untagged keys and
    /// indexes, propagates unchanged. When one row violates several of them, the rule is of the one that the database reports.
    /// </summary>
    /// <param name="dbContext">The context.</param>
    /// <param name="parser">The provider's violation parser.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of state entries written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dbContext"/> or <paramref name="parser"/> is <see langword="null"/>.</exception>
    /// <exception cref="UniqueConstraintViolationException">A tagged key or unique index was violated.</exception>
    public static async Task<int> SaveChangesTranslatingUniqueViolations(this DbContext dbContext, IConstraintViolationParser parser, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(parser);

        try
        {
            return await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (TryGetRule(dbContext, parser, exception, out var rule))
        {
            throw new UniqueConstraintViolationException(rule, exception);
        }
    }

    /// <summary>
    /// Saves all changes like <see cref="SaveChangesTranslatingUniqueViolations"/>, and additionally reports a row that changed or
    /// disappeared since it was read: a <see cref="DbUpdateConcurrencyException"/>, and a violation of a foreign key to a record that
    /// <see cref="RecordVersionBuilderExtensions.IsRecordVersion"/> declares, become a <see cref="ConcurrencyConflictException"/> with the
    /// provider exception kept as the inner exception. Violations of tagged keys and unique indexes become
    /// <see cref="UniqueConstraintViolationException"/>; every other failure propagates unchanged.
    /// </summary>
    /// <param name="dbContext">The context.</param>
    /// <param name="parser">The provider's violation parser.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of state entries written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dbContext"/> or <paramref name="parser"/> is <see langword="null"/>.</exception>
    /// <exception cref="UniqueConstraintViolationException">A tagged key or unique index was violated.</exception>
    /// <exception cref="ConcurrencyConflictException">A row changed or disappeared since it was read.</exception>
    /// <exception cref="InvalidOperationException">
    /// The model declares record versions and the context options lack <see cref="RecordVersionOptionsExtensions.UseRecordVersions"/>.
    /// </exception>
    public static async Task<int> SaveChangesTranslatingConflicts(this DbContext dbContext, IConstraintViolationParser parser, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(parser);
        RecordVersionInterceptor.EnsureRegistered(dbContext);

        try
        {
            return await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrencyConflictException(exception);
        }
        catch (DbUpdateException exception) when (TryGetRule(dbContext, parser, exception, out var rule))
        {
            throw new UniqueConstraintViolationException(rule, exception);
        }
        catch (DbUpdateException exception) when (parser.TryParse(exception, out var violation) && LostReference.IsToRecord(dbContext.Model, violation))
        {
            throw new ConcurrencyConflictException(exception);
        }
    }

    private static bool TryGetRule(DbContext dbContext, IConstraintViolationParser parser, DbUpdateException exception, [NotNullWhen(true)] out string? rule)
    {
        rule = parser.TryParse(exception, out var violation) && violation.Kind is ConstraintViolationKind.Unique
            ? UniqueRuleResolver.Resolve(dbContext.Model, violation)
            : null;
        return rule is not null;
    }
}
