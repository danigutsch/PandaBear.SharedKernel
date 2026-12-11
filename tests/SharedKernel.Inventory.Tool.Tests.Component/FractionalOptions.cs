using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Finds the options of the tool whose value is a fractional number, and reads their parsed values.</summary>
public static class FractionalOptions
{
    /// <summary>Gets every fractional option, as <c>command path --option</c>, in each culture a test reads it under.</summary>
    public static TheoryData<string, string> PathsInCultures()
    {
        var data = new TheoryData<string, string>();
        foreach (var path in All().Select(static entry => entry.Path).Order(StringComparer.Ordinal))
        {
            foreach (var culture in (string[])["de-DE", "en-US", "fr-FR", ""])
            {
                data.Add(path, culture);
            }
        }

        return data;
    }

    /// <summary>Gets every option of a fresh command tree whose value type is <see cref="double"/>, <see cref="float"/> or <see cref="decimal"/>.</summary>
    internal static IEnumerable<(string Path, Option Option)> All()
        => CommandTree.Flatten(InventoryCommandLine.Create())
            .SelectMany(static node => node.Command.Options
                .Where(static option => option.ValueType == typeof(double) || option.ValueType == typeof(float) || option.ValueType == typeof(decimal))
                .Select(option => ($"{node.Path[(node.Path.IndexOf(' ', StringComparison.Ordinal) + 1)..]} {option.Name}", option)));

    /// <summary>Reads the value a parse gave a fractional option.</summary>
    /// <param name="result">The parse result.</param>
    /// <param name="option">The option.</param>
    internal static double Read(ParseResult result, Option option) => option switch
    {
        Option<double> number => result.GetValue(number),
        Option<float> number => result.GetValue(number),
        Option<decimal> number => (double)result.GetValue(number),
        _ => throw new ArgumentException($"{option.Name} is not a fractional option.", nameof(option)),
    };
}
