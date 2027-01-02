using System.Globalization;

namespace SharedKernel.Vault.Workflows;

/// <summary>Formats the lines the commands print.</summary>
public static class CommandText
{
    /// <summary>Writes a labeled count, such as <c>Items: 3</c>.</summary>
    /// <param name="writer">Writer.</param>
    /// <param name="label">Label, with its indentation.</param>
    /// <param name="count">Count.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static void Count(TextWriter writer, string label, int count)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(label);
        writer.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{label}: {count}"));
    }
}
