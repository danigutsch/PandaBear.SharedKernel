using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>A comparison of a sampled value with a declared number, such as <c>== 1</c> or <c>&gt; 0</c>.</summary>
/// <param name="Operator">One of <c>==</c>, <c>!=</c>, <c>&gt;=</c>, <c>&lt;=</c>, <c>&gt;</c> or <c>&lt;</c>.</param>
/// <param name="Threshold">The finite number that the sample is compared with.</param>
internal sealed record StoreProofComparison(string Operator, double Threshold)
{
    private static readonly string[] Operators = ["==", "!=", ">=", "<=", ">", "<"];

    /// <summary>Gets the comparison as it is written in a declaration.</summary>
    internal string Text => string.Create(CultureInfo.InvariantCulture, $"{Operator} {Threshold}");

    /// <summary>Reads an operator followed by a finite decimal number.</summary>
    /// <exception cref="FormatException">The text is not a supported operator followed by a finite number.</exception>
    internal static StoreProofComparison Parse(string text)
    {
        var trimmed = text.Trim();
        var op = Operators.FirstOrDefault(candidate => trimmed.StartsWith(candidate, StringComparison.Ordinal))
            ?? throw new FormatException("A store proof expectation must start with ==, !=, >=, <=, > or <.");
        return double.TryParse(trimmed[op.Length..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? new(op, number)
            : throw new FormatException("A store proof expectation must end with a finite number.");
    }

    /// <summary>Gets whether the sample satisfies the comparison; a value that is not a number never does.</summary>
    internal bool Holds(double sample) => Operator switch
    {
        "==" => sample == Threshold,
        "!=" => !double.IsNaN(sample) && sample != Threshold,
        ">=" => sample >= Threshold,
        "<=" => sample <= Threshold,
        ">" => sample > Threshold,
        _ => sample < Threshold,
    };
}
