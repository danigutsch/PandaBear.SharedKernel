using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Workstation;

/// <summary>One existing rule, as <c>ufw status</c> or <c>ufw show added</c> prints it.</summary>
/// <param name="Text">The whole row.</param>
/// <param name="Action">The action in lowercase.</param>
/// <param name="Target">The ports with their protocol, <c>Anywhere</c> for every port, or the name of an application profile.</param>
/// <param name="Source">Where the traffic comes from: <c>Anywhere</c>, a network, or one address.</param>
/// <param name="IsLimited">Whether the rule is only for one interface, one address of the host, or one port of the source.</param>
/// <param name="IsIpv6">Whether the rule is only for IPv6.</param>
/// <param name="IsIncoming">Whether the rule is for traffic to the host itself.</param>
internal sealed record UfwRow(string Text, string Action, string Target, string Source, bool IsLimited, bool IsIpv6, bool IsIncoming)
{
    /// <summary>What ufw prints for every address or every port.</summary>
    public const string Anywhere = "Anywhere";

    /// <summary>Gets the interface of the host that the traffic comes in on, or <see langword="null"/> when the rule names none.</summary>
    public string? Interface { get; init; }

    /// <summary>Reads a row of <c>ufw status</c>, or returns <see langword="null"/> when it is not a rule of a known shape.</summary>
    public static UfwRow? FromStatus(string text)
    {
        string[] words = [.. text.Split(' ').Where(static word => word is not ['(', ..])];
        var at = Array.FindIndex(words, static word => word is "ALLOW" or "LIMIT" or "DENY" or "REJECT");
        if (at <= 0 || at == words.Length - 1)
        {
            return null;
        }

        var isIncoming = words[at + 1] is not ("OUT" or "FWD");
        var from = words[(at + (words[at + 1] is "IN" or "OUT" or "FWD" ? 2 : 1))..];
        var (target, device) = WithoutInterface(words[..at]);
        var (source, sourceDevice) = WithoutInterface(from);
        var isLimited = device is not null || sourceDevice is not null || source.Length != 1;
        var isIpv6 = text.Contains("(v6)", StringComparison.Ordinal) || IsIpv6Address(target) || IsIpv6Address(source);
        if (target.Length > 0 && Address(target[0]) is not null)
        {
            isLimited = true;
            target = target.Length > 1 ? target[1..] : [Anywhere];
        }

        return new UfwRow(text, words[at].ToLowerInvariant(), string.Join(' ', target), source.FirstOrDefault() ?? Anywhere, isLimited, isIpv6, isIncoming)
        {
            Interface = device,
        };
    }

    /// <summary>Reads a row of <c>ufw show added</c>, or returns <see langword="null"/> when it is not a rule of a known shape.</summary>
    public static UfwRow? FromStored(string text)
    {
        var words = text.Split(' ');
        if (words is ["ufw", "route", ..])
        {
            return new UfwRow(text, string.Empty, string.Empty, string.Empty, IsLimited: true, IsIpv6: false, IsIncoming: false);
        }

        return words is ["ufw", ("allow" or "limit" or "deny" or "reject") and var action, _, ..] ? new UfwStoredWords(text, action, words[2..]).Read() : null;
    }

    /// <summary>Reads a network of either family, or one address, or returns <see langword="null"/>. A number alone is a port.</summary>
    public static IPNetwork? Address(string text)
    {
        if (!text.Contains('.', StringComparison.Ordinal) && !text.Contains("::", StringComparison.Ordinal) && text.Count(static character => character == ':') < 2)
        {
            return null;
        }

        var hasLength = text.Contains('/', StringComparison.Ordinal);
        return IPNetwork.TryParse(hasLength ? text : text + (text.Contains(':', StringComparison.Ordinal) ? "/128" : "/32"), out var network) ? network : null;
    }

    /// <summary>
    /// Reports whether the rule decides traffic of a declared one. A rule for some source addresses only does not decide a declared one for every
    /// address, and everything that is not understood counts as a rule for the port.
    /// </summary>
    public bool Decides(UfwRule rule)
    {
        if (!IsIncoming || !Covers(rule))
        {
            return false;
        }

        return rule.From is null
            ? IsLimited || Address(Source) is null
            : Address(Source) is null || rule.Overlaps(Source);
    }

    /// <summary>Reports whether a text names the declared port or a port of the declared range anywhere.</summary>
    public static bool Mentions(string text, UfwRule rule)
    {
        var (first, last) = Range(rule.PortWithoutProtocol)!.Value;
        return new string([.. text.Select(static character => char.IsAsciiDigit(character) ? character : ' ')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Any(number => Port(number) is { } port && port >= first && port <= last);
    }

    private static bool IsIpv6Address(string[] words) => words.Length > 0 && Address(words[0]) is { BaseAddress.AddressFamily: AddressFamily.InterNetworkV6 };

    private static (string[] Words, string? Interface) WithoutInterface(string[] words) => words is [.. var rest, "on", var device] ? (rest, device) : (words, null);

    private static (int First, int Last)? Range(string text) => text.Split(':') switch
    {
        [var one] when Port(one) is { } port => (port, port),
        [var start, var end] when Port(start) is { } first && Port(end) is { } last => (first, last),
        _ => null,
    };

    private static int? Port(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) ? port : null;

    /// <summary>Reports whether the ports include one of the declared rule. A name that is not declared as an alias counts when it mentions the port.</summary>
    private bool Covers(UfwRule rule)
    {
        if (Target == rule.Port || rule.Aliases.Contains(Target, StringComparer.Ordinal))
        {
            return true;
        }

        var parts = Target.Split('/');
        if (parts is [_, var protocol] && protocol != rule.Protocol)
        {
            return false;
        }

        var ranges = parts[0].Split(',').Select(Range).ToArray();
        var (first, last) = Range(rule.PortWithoutProtocol)!.Value;
        return parts[0] == Anywhere
            || (ranges.Contains(null) ? Mentions(Target, rule) : ranges.Any(range => range!.Value.First <= last && range.Value.Last >= first));
    }
}
