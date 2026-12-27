namespace SharedKernel.Workstation;

/// <summary>One table header or one assignment of a TOML text, with the lines that it takes.</summary>
/// <param name="Path">The full path of the key, with the one of its table.</param>
/// <param name="Value">The text of the value, or the opening brackets of a header.</param>
/// <param name="Start">Where the first line starts.</param>
/// <param name="End">Where the line after it starts.</param>
internal sealed record TomlStatement(string[] Path, string Value, int Start, int End)
{
    /// <summary>The value of the header of a table.</summary>
    public const string Table = "[";

    /// <summary>The value of the header of an entry in a list of tables.</summary>
    public const string TableEntry = "[[";

    /// <summary>Gets whether the statement is a header.</summary>
    public bool IsHeader => Value is Table or TableEntry;

    /// <summary>Gets a text that is equal for two statements with the same path and the same value.</summary>
    public string Identity => string.Join('\0', [.. Path, Value]);
}
