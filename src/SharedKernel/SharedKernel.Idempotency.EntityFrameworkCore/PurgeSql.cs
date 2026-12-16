using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace SharedKernel.Idempotency.EntityFrameworkCore;

/// <summary>The select, delete, reporting delete and count statements built from the mapped table and column names.</summary>
/// <param name="Select">Selects and locks one batch of expired entries.</param>
/// <param name="Delete">Deletes the selected entries that no guard holds.</param>
/// <param name="DeleteReturning">Deletes like <paramref name="Delete"/> and returns the removed rows.</param>
/// <param name="Count">Counts the expired entries that are held or unattributed.</param>
internal sealed record PurgeSql(string Select, string Delete, string DeleteReturning, string Count)
{
    /// <summary>Builds the statements using the column and table names of the mapped idempotency entity.</summary>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="entityType"/> is not mapped to a table.</exception>
    public static PurgeSql For(IEntityType entityType, bool inclusiveCutoff)
    {
        var storeObject = StoreObjectIdentifier.Table(
            entityType.GetTableName() ?? throw new InvalidOperationException("Idempotency table name is not configured."),
            entityType.GetSchema());
        var table = FormatTableName(storeObject.Schema, storeObject.Name);
        var scope = FormatIdentifier(GetColumnName(entityType, nameof(IdempotencyEntryEntity.Scope), storeObject));
        var key = FormatIdentifier(GetColumnName(entityType, nameof(IdempotencyEntryEntity.Key), storeObject));
        var startedAt = FormatIdentifier(GetColumnName(entityType, nameof(IdempotencyEntryEntity.StartedAt), storeObject));
        var completedAt = FormatIdentifier(GetColumnName(entityType, nameof(IdempotencyEntryEntity.CompletedAt), storeObject));
        var owner = FormatIdentifier(GetColumnName(entityType, nameof(IdempotencyEntryEntity.RetentionOwner), storeObject));

        var touched = $"COALESCE(entry.{completedAt}, entry.{startedAt})";
        var inScope = $"(NOT @restricted OR starts_with(entry.{scope}, @scopePrefix))";
        var comparison = inclusiveCutoff ? "<=" : "<";
        var candidate = $"{touched} {comparison} @cutoff AND {inScope}";
        var isHeld = $"entry.{owner} = ANY(@held)";
        var isUnattributed = $"entry.{owner} IS NULL AND @tracked AND starts_with(entry.{scope}, @prefix)";
        var delete = $"""
            DELETE FROM {table} AS target
            USING unnest(@scopes, @keys) AS selected(purge_scope, purge_key)
            WHERE target.{scope} = selected.purge_scope
                AND target.{key} = selected.purge_key
                AND NOT COALESCE(target.{owner} = ANY(@guardHeld), FALSE)
            """;

        return new PurgeSql(
            $"""
            SELECT entry.{scope}, entry.{key}, entry.{owner}
            FROM {table} AS entry
            WHERE {candidate}
                AND NOT COALESCE({isHeld}, FALSE)
                AND NOT ({isUnattributed})
            ORDER BY {touched}, entry.{scope}, entry.{key}
            LIMIT @batch
            FOR UPDATE SKIP LOCKED
            """,
            delete,
            $"""
            {delete}
            RETURNING target.{scope}, target.{key}, target.{startedAt}, target.{completedAt}, target.{owner}
            """,
            $"""
            SELECT
                (SELECT COUNT(*) FROM {table} AS entry WHERE {candidate} AND {isHeld}) AS "Held",
                (SELECT COUNT(*) FROM {table} AS entry WHERE {candidate} AND {isUnattributed}) AS "Unattributed"
            """);
    }

    private static string GetColumnName(IEntityType entityType, string propertyName, StoreObjectIdentifier storeObject) =>
        entityType.FindProperty(propertyName)?.GetColumnName(storeObject)
        ?? throw new InvalidOperationException($"Idempotency column for '{propertyName}' is not configured.");

    private static string FormatTableName(string? schema, string table) => schema is null
        ? FormatIdentifier(table)
        : $"{FormatIdentifier(schema)}.{FormatIdentifier(table)}";

    private static string FormatIdentifier(string identifier) => $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
