using System.Text.RegularExpressions;

namespace SharedKernel.Workstation;

/// <summary>
/// The closed forms of the values of the guest. Each value reaches a command line of root or the configuration of a service, so none can hold a
/// space, a quotation mark, a line break, or the start of an option.
/// </summary>
internal static partial class GuestForm
{
    /// <summary>The longest name of a network interface.</summary>
    public const int MaxInterface = 15;

    /// <summary>Reports whether a value is a name in lowercase letters, digits, and hyphens that starts with a letter and has at most 31 characters.</summary>
    public static bool IsIdentifier(string value) => Identifier.IsMatch(value);

    /// <summary>Reports whether a value is the name of a login account.</summary>
    public static bool IsAccount(string value) => Account.IsMatch(value);

    /// <summary>Reports whether a value is a whole number of gibibytes, such as <c>8GiB</c>.</summary>
    public static bool IsSize(string value) => Size.IsMatch(value);

    /// <summary>Reports whether a value is an absolute path of plain names, none of which starts with a dot.</summary>
    public static bool IsPath(string value) => value.Length <= 200 && AbsolutePath.IsMatch(value);

    /// <summary>Reports whether a value is a domain name, optionally with <c>*.</c> before it.</summary>
    public static bool IsDomain(string value) => value.Length <= 255 && Domain.IsMatch(value);

    /// <summary>Reports whether a value is a lowercase hexadecimal SHA-256.</summary>
    public static bool IsDigest(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigitLower);

    /// <summary>Returns the problem of the first check that does not hold, or <see langword="null"/>.</summary>
    /// <param name="checks">What holds for a valid value, and the problem otherwise.</param>
    public static string? First(params ReadOnlySpan<(bool Holds, string Problem)> checks)
    {
        foreach (var (holds, problem) in checks)
        {
            if (!holds)
            {
                return problem;
            }
        }

        return null;
    }

    /// <summary>Returns the problem of a part of a section with the name of the part before it, or <see langword="null"/>.</summary>
    public static string? Within(string part, string? problem) => problem is null ? null : $"{part}.{problem}";

    [GeneratedRegex(@"\A[a-z][a-z0-9-]{0,30}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier { get; }

    [GeneratedRegex(@"\A[a-z_][a-z0-9_-]{0,30}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Account { get; }

    [GeneratedRegex(@"\A[1-9][0-9]{0,5}GiB\z", RegexOptions.CultureInvariant)]
    private static partial Regex Size { get; }

    [GeneratedRegex(@"\A(/[A-Za-z0-9][A-Za-z0-9._-]*)+\z", RegexOptions.CultureInvariant)]
    private static partial Regex AbsolutePath { get; }

    [GeneratedRegex(@"\A(\*\.)?([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Domain { get; }
}
