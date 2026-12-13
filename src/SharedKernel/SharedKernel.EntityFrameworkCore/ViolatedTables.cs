using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>Finds the tables of a model that a constraint violation can be about.</summary>
internal static class ViolatedTables
{
    /// <summary>
    /// Finds the tables with the reported name, or every table when the provider reports none. Two schemas can hold a table and a constraint
    /// of the same name. A table mapped to the reported schema wins; otherwise the table is one that the model leaves in the default schema
    /// of the connection.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="violation">The provider's report.</param>
    /// <returns>The tables.</returns>
    public static IEnumerable<ITable> Find(IModel model, ConstraintViolation violation)
    {
        var tables = model.GetRelationalModel().Tables.Where(table => violation.Table is null || AreSame(table.Name, violation.Table));
        if (violation.Schema is null)
        {
            return tables;
        }

        var inSchema = tables.Where(table => AreSame(table.Schema, violation.Schema)).ToList();
        return inSchema.Count > 0 ? inSchema : tables.Where(static table => table.Schema is null);
    }

    /// <summary>Compares two database names, ignoring case.</summary>
    /// <param name="left">A name.</param>
    /// <param name="right">The other name.</param>
    /// <returns><see langword="true"/> when the names are the same.</returns>
    public static bool AreSame(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
