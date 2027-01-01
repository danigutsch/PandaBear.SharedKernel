using System.Globalization;
using System.Text;

namespace SharedKernel.Npgsql.Testing;

/// <summary>Orders catalog objects and writes the report of the differences between two snapshots.</summary>
internal static class PostgreSqlCatalogDifferences
{
    /// <summary>Orders objects by kind, then by ordinal schema, table, and name, with a missing table or name first.</summary>
    public static int Compare(PostgreSqlCatalogObject? left, PostgreSqlCatalogObject? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null || right is null)
        {
            return left is null ? -1 : 1;
        }

        var result = left.Kind.CompareTo(right.Kind);
        if (result == 0)
        {
            result = string.CompareOrdinal(left.Schema, right.Schema);
        }

        if (result == 0)
        {
            result = string.CompareOrdinal(left.Table, right.Table);
        }

        return result == 0 ? string.CompareOrdinal(left.Name, right.Name) : result;
    }

    /// <summary>Returns the report of the objects missing from, unexpected in, or changed in <paramref name="actual"/>; empty when none differ.</summary>
    public static string Describe(IReadOnlyList<PostgreSqlCatalogObject> expected, IReadOnlyList<PostgreSqlCatalogObject> actual)
    {
        var lines = Differences(expected, actual);
        if (lines.Count == 0)
        {
            return string.Empty;
        }

        var report = new StringBuilder(string.Create(
            CultureInfo.InvariantCulture, $"The PostgreSQL catalog differs from the expected snapshot in {lines.Count} object(s):"));
        foreach (var line in lines)
        {
            report.Append("\n  ").Append(line);
        }

        return report.ToString();
    }

    private static List<string> Differences(IReadOnlyList<PostgreSqlCatalogObject> expected, IReadOnlyList<PostgreSqlCatalogObject> actual)
    {
        var lines = new List<string>();
        int e = 0, a = 0;
        while (e < expected.Count || a < actual.Count)
        {
            var order = e == expected.Count ? 1 : a == actual.Count ? -1 : Compare(expected[e], actual[a]);
            if (order < 0)
            {
                lines.Add(Entry("missing", expected[e++]));
            }
            else if (order > 0)
            {
                lines.Add(Entry("unexpected", actual[a++]));
            }
            else
            {
                var (before, after) = (expected[e++], actual[a++]);
                if (!string.Equals(before.Definition, after.Definition, StringComparison.Ordinal))
                {
                    lines.Add("changed " + after.DisplayName + "\n    expected: " + Indent(before.Definition) + "\n    actual:   " + Indent(after.Definition));
                }
            }
        }

        return lines;
    }

    private static string Entry(string state, PostgreSqlCatalogObject item) =>
        item.Definition.Length == 0 ? state + " " + item.DisplayName : state + " " + item.DisplayName + ": " + Indent(item.Definition);

    private static string Indent(string definition) => definition.Replace("\n", "\n      ", StringComparison.Ordinal);
}
