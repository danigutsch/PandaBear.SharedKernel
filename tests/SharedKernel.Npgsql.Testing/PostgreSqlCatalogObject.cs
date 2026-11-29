using System.Text;

namespace SharedKernel.Npgsql.Testing;

/// <summary>One object of a <see cref="PostgreSqlCatalogSnapshot"/>, identified by its kind, schema, table, and name.</summary>
/// <param name="Kind">The kind of the object.</param>
/// <param name="Schema">The schema that holds the object, or that the object is.</param>
/// <param name="Table">The table of a column, constraint, index, or trigger; otherwise <see langword="null"/>.</param>
/// <param name="Name">
/// The name of the object; <see langword="null"/> for a schema. A function's name includes its argument types, so
/// overloads stay distinct.
/// </param>
/// <param name="Definition">The structural definition that a comparison checks; empty for a schema.</param>
public sealed record PostgreSqlCatalogObject(
    PostgreSqlCatalogObjectKind Kind, string Schema, string? Table, string? Name, string Definition)
{
    /// <summary>Gets the kind and the quoted, dot-separated identity of the object, such as <c>column "public"."orders"."total"</c>.</summary>
    public string DisplayName
    {
        get
        {
            var text = new StringBuilder(KindName).Append(' ');
            AppendQuoted(text, Schema);
            foreach (var part in new[] { Table, Name })
            {
                if (part is not null)
                {
                    AppendQuoted(text.Append('.'), part);
                }
            }

            return text.ToString();
        }
    }

    private string KindName => Kind switch
    {
        PostgreSqlCatalogObjectKind.Schema => "schema",
        PostgreSqlCatalogObjectKind.Table => "table",
        PostgreSqlCatalogObjectKind.Column => "column",
        PostgreSqlCatalogObjectKind.Constraint => "constraint",
        PostgreSqlCatalogObjectKind.Index => "index",
        PostgreSqlCatalogObjectKind.Trigger => "trigger",
        PostgreSqlCatalogObjectKind.View => "view",
        PostgreSqlCatalogObjectKind.Sequence => "sequence",
        _ => "function",
    };

    private static void AppendQuoted(StringBuilder text, string identifier) =>
        text.Append('"').Append(identifier.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
}
