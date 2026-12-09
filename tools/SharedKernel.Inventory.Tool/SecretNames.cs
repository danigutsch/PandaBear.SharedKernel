namespace SharedKernel.Inventory.Tool;

/// <summary>Decides, from a name alone, whether the value under it may be a credential, so that no check prints it.</summary>
internal static class SecretNames
{
    private static readonly string[] Fragments = ["password", "passwd", "secret", "token", "credential", "private", "apikey", "api_key", "api-key", "auth", "_key", "-key", ".key"];

    /// <summary>Returns whether the name looks like it holds a credential.</summary>
    internal static bool Looks(string name)
        => Fragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase)) || name.EndsWith("key", StringComparison.OrdinalIgnoreCase);
}
