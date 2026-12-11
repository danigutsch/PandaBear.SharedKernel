namespace SharedKernel.Inventory.Tool;

/// <summary>The rows that a placeholder can name: the row being produced first, then each enclosing row.</summary>
/// <param name="Row">The fields of this row.</param>
/// <param name="Outer">The enclosing scope, or <see langword="null"/> for the outermost.</param>
internal sealed record TemplateScope(IReadOnlyDictionary<string, object?> Row, TemplateScope? Outer)
{
    /// <summary>Finds a dotted path such as <c>owner.groups</c>: its first name in the nearest row that has it, the rest inside that value.</summary>
    /// <exception cref="FormatException">No row has the first name, or a later name is missing.</exception>
    internal object? Lookup(string path)
    {
        var names = path.Split('.');
        for (var scope = this; scope is not null; scope = scope.Outer)
        {
            if (scope.Row.TryGetValue(names[0], out var value))
            {
                return Walk(value, names);
            }
        }

        throw new FormatException("A placeholder names a field that no row has.");
    }

    private static object? Walk(object? value, string[] names)
    {
        foreach (var name in names.Skip(1))
        {
            value = value is IReadOnlyDictionary<string, object?> row && row.TryGetValue(name, out var next)
                ? next : throw new FormatException("A placeholder names a field that no row has.");
        }

        return value;
    }
}
