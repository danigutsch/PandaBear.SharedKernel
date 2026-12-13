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
    internal static string? Resolve(IModel model, ConstraintViolation violation)
    {
        foreach (var table in ViolatedTables.Find(model, violation))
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

    private static bool Matches(ITable table, string name, IReadOnlyList<IColumn> columns, ConstraintViolation violation)
    {
        if (ViolatedTables.AreSame(name, violation.ConstraintName))
        {
            return true;
        }

        return ViolatedTables.AreSame(table.Name, violation.Table)
            && columns.Count == violation.Columns.Count
            && columns.All(column => violation.Columns.Contains(column.Name, StringComparer.OrdinalIgnoreCase));
    }

    private static string? FindRule(IEnumerable<IReadOnlyAnnotatable> mapped) =>
        mapped.Select(static source => source.FindAnnotation(UniqueRuleBuilderExtensions.AnnotationName)?.Value).OfType<string>().FirstOrDefault();
}
