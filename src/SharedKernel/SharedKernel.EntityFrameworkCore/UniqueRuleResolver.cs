using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>Finds the rule of the key or unique index that a provider reported as violated.</summary>
internal static class UniqueRuleResolver
{
    /// <summary>Matches a violation to a rule-tagged key or unique index of the model.</summary>
    /// <param name="model">The model.</param>
    /// <param name="violation">The provider's report.</param>
    /// <returns>The rule name, or <see langword="null"/> when nothing tagged matches.</returns>
    internal static string? Resolve(IModel model, UniqueViolation violation)
    {
        foreach (var table in FindTables(model, violation))
        {
            foreach (var constraint in table.UniqueConstraints)
            {
                if (Matches(table, constraint.Name, constraint.Columns, violation) && FindRule(constraint.MappedKeys) is { } keyRule)
                {
                    return keyRule;
                }
            }

            foreach (var index in table.Indexes)
            {
                if (index.IsUnique && Matches(table, index.Name, index.Columns, violation) && FindRule(index.MappedIndexes) is { } indexRule)
                {
                    return indexRule;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Two schemas can hold a table and a constraint of the same name. A table mapped to the reported schema wins; otherwise the table is
    /// one that the model leaves in the default schema of the connection.
    /// </summary>
    private static IEnumerable<ITable> FindTables(IModel model, UniqueViolation violation)
    {
        var tables = model.GetRelationalModel().Tables.Where(table => violation.Table is null || AreSame(table.Name, violation.Table));
        if (violation.Schema is null)
        {
            return tables;
        }

        var inSchema = tables.Where(table => AreSame(table.Schema, violation.Schema)).ToList();
        return inSchema.Count > 0 ? inSchema : tables.Where(static table => table.Schema is null);
    }

    private static bool Matches(ITable table, string name, IReadOnlyList<IColumn> columns, UniqueViolation violation)
    {
        if (AreSame(name, violation.ConstraintName))
        {
            return true;
        }

        return AreSame(table.Name, violation.Table)
            && columns.Count == violation.Columns.Count
            && columns.All(column => violation.Columns.Contains(column.Name, StringComparer.OrdinalIgnoreCase));
    }

    private static string? FindRule(IEnumerable<IReadOnlyAnnotatable> mapped) =>
        mapped.Select(static source => source.FindAnnotation(UniqueRuleBuilderExtensions.AnnotationName)?.Value).OfType<string>().FirstOrDefault();

    private static bool AreSame(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
