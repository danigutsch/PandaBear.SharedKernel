namespace SharedKernel.Inventory.Tool;

/// <summary>Judges one short volume: persistence is a bind mount under the portable data root, never a named volume, and no absolute host path is baked into a stack.</summary>
internal static class ImageParityMount
{
    /// <summary>Returns what is wrong with the mount, or <see langword="null"/> when it satisfies the contract.</summary>
    /// <param name="mount">The short volume, <c>source:target:options</c>.</param>
    /// <param name="values">The documented example values of the stack.</param>
    /// <param name="dataRootVariable">The name of the data root variable.</param>
    public static string? Judge(string mount, IReadOnlyDictionary<string, string> values, string dataRootVariable)
    {
        var source = ComposeInterpolation.VolumeSource(mount);

        // WHY: the one absolute source with no portable form is a monitoring agent that measures the machine it runs on and reads it through /host. Read-only only:
        // the exemption is for reading a machine, not for handing a container its disk.
        if (source.StartsWith("${" + dataRootVariable + "}", StringComparison.Ordinal) || mount.StartsWith("/:/host:ro", StringComparison.Ordinal))
        {
            return null;
        }

        // WHY: other variable sources are legitimate when the example file documents a relative local default.
        var resolved = ComposeInterpolation.Substitute(source, values);
        if (resolved.Contains("${", StringComparison.Ordinal))
        {
            return $"mount source '{source}' uses a variable that .env.example does not document";
        }

        if (values.TryGetValue(dataRootVariable, out var root) && ComposeInterpolation.IsUnderDataRoot(resolved, root))
        {
            return null;
        }

        return resolved.StartsWith('/', StringComparison.Ordinal) ? $"absolute host path '{source}' is not portable"
            : resolved.StartsWith('.', StringComparison.Ordinal) ? null
            : $"mount source '{source}' is neither a declared data path nor a relative path";
    }
}
