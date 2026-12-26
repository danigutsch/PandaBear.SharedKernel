namespace SharedKernel.Repositories;

/// <summary>One entry of the Git configuration.</summary>
/// <param name="Scope">The scope that Git names, such as <c>global</c> or <c>local</c>.</param>
/// <param name="Origin">Where the entry comes from, such as <c>file:</c> and a path.</param>
/// <param name="Key">The name. A subsection keeps its case and can hold a credential.</param>
/// <param name="Value">The value, which is empty when the entry has none.</param>
internal sealed record SigningSetting(string Scope, string Origin, string Key, string Value)
{
    /// <summary>Gets whether the repository or its worktree sets the entry, and not the person.</summary>
    public bool IsOfRepository => Scope is "local" or "worktree";

    /// <summary>Gets the name with <c>*</c> for a subsection, because it can hold a credential.</summary>
    public string SafeKey
    {
        get
        {
            var first = Key.IndexOf('.', StringComparison.Ordinal);
            var last = Key.LastIndexOf('.', StringComparison.Ordinal);
            return first == last ? Key : Key[..first] + ".*" + Key[last..];
        }
    }
}
