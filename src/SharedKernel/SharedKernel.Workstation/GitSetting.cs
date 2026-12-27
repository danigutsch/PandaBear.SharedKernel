using System.Text.RegularExpressions;

namespace SharedKernel.Workstation;

/// <summary>One credential helper, path rule, or conditional include of the user, as Git reads it.</summary>
/// <param name="IsLocal">Whether the setting comes from <c>.gitconfig</c>, which Git reads after the global configuration.</param>
/// <param name="File">The file that holds the setting.</param>
/// <param name="Key">The key as Git prints it.</param>
/// <param name="Value">The value, or <see langword="null"/> for a key without one.</param>
internal sealed partial record GitSetting(bool IsLocal, string File, string Key, string? Value)
{
    /// <summary>The keys that decide which helper Git asks, for <c>--get-regexp</c>.</summary>
    public const string Keys = @"^(credential(\..*)?\.(helper|usehttppath)|includeif\..+\.path)$";

    /// <summary>The keys that decide whether the path of an address counts, for <c>--get-regexp</c>.</summary>
    public const string PathRuleKeys = @"^credential(\..*)?\.usehttppath$";

    /// <summary>The keys of helpers, for <c>--get-regexp</c>.</summary>
    public const string HelperKeys = @"^credential(\..*)?\.helper$";

    /// <summary>Gets whether the setting names or clears helpers.</summary>
    public bool IsHelper => Key.StartsWith("credential.", StringComparison.Ordinal) && Key.EndsWith(".helper", StringComparison.Ordinal);

    /// <summary>Gets whether the setting includes a file only for some repositories.</summary>
    public bool IsConditional => Key.StartsWith("includeif.", StringComparison.Ordinal);

    /// <summary>Gets whether the setting clears the helpers before it.</summary>
    public bool Clears => IsHelper && Value is { Length: 0 };

    /// <summary>Gets whether the setting names a helper.</summary>
    public bool NamesHelper => IsHelper && Value is { Length: > 0 };

    /// <summary>Gets the address or pattern that limits a helper, or an empty text.</summary>
    public string Scope => Key.Length > "credential..helper".Length ? Key["credential.".Length..^".helper".Length] : string.Empty;

    /// <summary>Gets the key for a message, without the user, the password, or the token that an address in it can have.</summary>
    public string ShownKey => Shown(Key);

    /// <summary>Returns a text with addresses for a message, without the user, the password, or the token of any of them.</summary>
    public static string Shown(string address) => UserInformation.Replace(address, "***@");

    // WHY: A token can stand in the place of the user. An address in a key can also have no scheme.
    [GeneratedRegex(@"(?<=//|^credential\.|^includeif\.hasconfig:remote\.\*\.url:)[^/]*@", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex UserInformation { get; }
}
