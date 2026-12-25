using System.Globalization;

namespace SharedKernel.Packages;

/// <summary>The rules that several sections of the declaration share. A broken rule names the JSON path of the entry.</summary>
internal static class SetupRules
{
    /// <summary>The rule of a plain identifier, without a final period.</summary>
    public const string IdentifierRule = "must start with a letter or digit and hold only letters, digits, '.', '_', and '-'";
    private const int MaxIdentifierLength = 100;
    private static readonly string[] Architectures = ["amd64", "arm64", "armhf", "i386", "ppc64el", "riscv64", "s390x"];

    /// <summary>Checks every entry and that none repeats the identity of an earlier one.</summary>
    public static T[] Each<T>(string section, T[]? entries, Action<string, T> check, Func<T, string> identity)
        where T : class
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (var index = 0; index < (entries?.Length ?? 0); index++)
        {
            var path = string.Create(CultureInfo.InvariantCulture, $"{section}[{index}]");

            // WHY: RespectNullableAnnotations does not cover array elements.
            Require(entries![index] is not null, path, "must not be null.");
            check(path, entries[index]);
            Require(seen.Add(identity(entries[index])), path, $"repeats {identity(entries[index])}.");
        }

        return entries ?? [];
    }

    /// <summary>Reports whether a value is a plain identifier, which is also a safe file name.</summary>
    public static bool ValidIdentifier(string value) => value is { Length: > 0 and <= MaxIdentifierLength } && char.IsAsciiLetterOrDigit(value[0])
        && value.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    /// <summary>Requires a plain identifier.</summary>
    public static void RequireIdentifier(string path, string value) => Require(ValidIdentifier(value), path, IdentifierRule + ".");

    /// <summary>Requires a SHA-256 in hexadecimal digits.</summary>
    public static void RequireDigest(string path, string value) =>
        Require(value.Length == 64 && value.All(char.IsAsciiHexDigit), path, "must be 64 hexadecimal digits.");

    /// <summary>Requires a Debian architecture or one of <paramref name="others"/>.</summary>
    public static void RequireArchitecture(string path, string value, params string[] others)
    {
        string[] known = [.. Architectures, .. others];
        Require(known.Contains(value, StringComparer.Ordinal), path, $"must be one of {string.Join(", ", known)}.");
    }

    /// <summary>Requires an absolute HTTPS address without user information.</summary>
    public static Uri RequireAddress(string path, string value)
    {
        var valid = Uri.TryCreate(value, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps
            && address.UserInfo.Length == 0 && !value.Any(char.IsControl);
        Require(valid, path, "must be an absolute https address without user information.");
        return address!;
    }

    /// <summary>Requires an address that is safe in a file that root reads and on an elevated command line.</summary>
    public static void RequirePlainAddress(string path, string value)
    {
        var address = RequireAddress(path, value);
        Require(
            address.IsDefaultPort && address.Query.Length == 0 && address.Fragment.Length == 0 && !value.Contains('?', StringComparison.Ordinal) && !value.Contains('#', StringComparison.Ordinal)
            && address.Host.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')
            && address.AbsolutePath.All(static c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '_' or '-'),
            path, "must have the default port, no query or fragment, and only letters, digits, '/', '.', '_', and '-' in its path.");
    }

    /// <summary>Throws with the JSON path and the rule unless <paramref name="valid"/>.</summary>
    /// <exception cref="InvalidOperationException">The rule is broken.</exception>
    public static void Require(bool valid, string path, string rule)
    {
        if (!valid)
        {
            throw PackagesConfiguration.Invalid($"{path} {rule}");
        }
    }
}
