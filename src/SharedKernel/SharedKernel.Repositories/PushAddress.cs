using System.Text.RegularExpressions;

namespace SharedKernel.Repositories;

/// <summary>Decides whether a branch may be pushed to the address of a remote.</summary>
internal static partial class PushAddress
{
    /// <summary>
    /// Returns whether an address is an <c>https://</c> URL without a user name, or an <c>ssh://</c> URL or
    /// <c>host:path</c> without a password and with a user name of at most 64 characters. Every other form is refused: a local path, an unencrypted protocol, a remote
    /// helper such as <c>ext::</c>, a query, a control character, and a user or host that SSH could read as an option.
    /// </summary>
    public static bool IsAccepted(string address) =>
        !address.Any(static character => char.IsControl(character) || character == '\\')
        && (Https().IsMatch(address) || Ssh().IsMatch(address) || HostAndPath().IsMatch(address));

    [GeneratedRegex(@"^https://(?:[A-Za-z0-9_][A-Za-z0-9._-]*|\[[0-9A-Fa-f:.]+\])(?::[0-9]{1,5})?/[^?#]+\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Https();

    [GeneratedRegex(@"^ssh://(?:[A-Za-z0-9_][A-Za-z0-9._-]{0,63}@)?(?:[A-Za-z0-9_][A-Za-z0-9._-]*|\[[0-9A-Fa-f:.]+\])(?::[0-9]{1,5})?/[^?#]+\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Ssh();

    [GeneratedRegex(@"^(?!(?i:https?|ssh|git|file|ftps?|rsync):)(?:[A-Za-z0-9_][A-Za-z0-9._-]{0,63}@)?(?:[A-Za-z0-9_][A-Za-z0-9._-]+|\[[0-9A-Fa-f:.]+\]):(?!:|//)[^?#]+\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HostAndPath();
}
