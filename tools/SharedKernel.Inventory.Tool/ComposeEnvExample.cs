namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the <c>.env.example</c> of a stack: the documented names and example values that the contract resolves mounts against. The values are examples, never printed.</summary>
internal static class ComposeEnvExample
{
    /// <summary>Returns the <c>NAME=value</c> pairs, skipping blank lines, comments and lines without <c>=</c>.</summary>
    internal static Dictionary<string, string> Read(string text)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (line.Length > 0 && line[0] != '#' && equals >= 0)
            {
                values[line[..equals].Trim()] = line[(equals + 1)..].Trim();
            }
        }

        return values;
    }
}
