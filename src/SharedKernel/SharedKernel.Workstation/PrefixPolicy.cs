using System.Globalization;
using System.Net;

namespace SharedKernel.Workstation;

/// <summary>One row of the prefix policy table, by which Windows orders the addresses of a name.</summary>
/// <param name="Text">The prefix as Windows prints it.</param>
/// <param name="Prefix">The prefix.</param>
/// <param name="Precedence">The precedence. A higher one comes first.</param>
/// <param name="Label">The label, which pairs the addresses of a source and a destination.</param>
internal sealed record PrefixPolicy(string Text, IPNetwork Prefix, uint Precedence, uint Label)
{
    /// <summary>Creates a row from its prefix.</summary>
    public static PrefixPolicy Create(string prefix, uint precedence, uint label) => new(prefix, IPNetwork.Parse(prefix), precedence, label);

    /// <summary>
    /// Reads the rows that <c>netsh</c> printed. Windows translates every other line, so a row is recognized by its number at the start.
    /// </summary>
    /// <exception cref="InvalidOperationException">A line that starts with a number is not a row, or a prefix is there twice.</exception>
    public static PrefixPolicy[] ParseTable(string output)
    {
        PrefixPolicy[] rows = [.. HostProgram.Lines(output).Where(static line => char.IsAsciiDigit(line[0])).Select(Parse)];
        return rows.DistinctBy(static row => row.Prefix).Count() == rows.Length
            ? rows
            : throw new InvalidOperationException("netsh printed a prefix policy twice.");
    }

    /// <summary>Reports whether another row has the same values, however its prefix is written.</summary>
    public bool Matches(PrefixPolicy other) => (Prefix, Precedence, Label) == (other.Prefix, other.Precedence, other.Label);

    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Text} {Precedence} {Label}");

    private static PrefixPolicy Parse(string line) =>
        line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is [var precedence, var label, var prefix]
        && uint.TryParse(precedence, NumberStyles.None, CultureInfo.InvariantCulture, out var first)
        && uint.TryParse(label, NumberStyles.None, CultureInfo.InvariantCulture, out var second)
        && prefix.Contains(':', StringComparison.Ordinal)
        && IPNetwork.TryParse(prefix, out var network)
            ? new PrefixPolicy(prefix, network, first, second)
            : throw new InvalidOperationException("netsh printed a prefix policy that is not understood.");
}
