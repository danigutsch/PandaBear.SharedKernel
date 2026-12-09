using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>A port, or a <c>low-high</c> range of ports, that is expected to listen, with the reason it is.</summary>
/// <param name="Key">A port number or <c>low-high</c>.</param>
/// <param name="Reason">Why the listener is expected; never blank, because a blank reason is an omission that looks like an answer.</param>
internal sealed record ListenerExpectation(string Key, string Reason)
{
    /// <summary>Returns whether <paramref name="text"/> is a port or a <c>low-high</c> range with <c>low</c> not above <c>high</c>.</summary>
    internal static bool IsKey(string text)
        => Range(text) is { } range ? range.Low <= range.High : Port(text) is not null;

    /// <summary>Returns whether the expectation names <paramref name="port"/>. Ranges exist for the NFS stack, whose ports differ after every reboot.</summary>
    internal bool Covers(int port)
        => Range(Key) is { } range ? range.Low <= port && port <= range.High : Port(Key) == port;

    private static (int Low, int High)? Range(string text)
        => text.Split('-') is [var low, var high] && Port(low) is { } l && Port(high) is { } h ? (l, h) : null;

    private static int? Port(string text)
        => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and <= 65535 ? port : null;
}
