using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>One step of a path into a document: a name in a mapping, or an index in a list.</summary>
/// <param name="Name">The mapping key, or <see langword="null"/> for an index.</param>
/// <param name="Index">The list index, used when <paramref name="Name"/> is <see langword="null"/>.</param>
internal readonly record struct PathStep(string? Name, int Index)
{
    /// <summary>Creates a mapping step.</summary>
    internal static PathStep Key(string name) => new(name, 0);

    /// <summary>Creates a list step.</summary>
    internal static PathStep At(int index) => new(null, index);

    /// <summary>Returns the step as dotted text: the key or the number.</summary>
    internal string Dotted() => Name ?? Index.ToString(CultureInfo.InvariantCulture);
}
