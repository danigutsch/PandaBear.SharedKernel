namespace SharedKernel.Workstation;

/// <summary>The kinds of files of the home directory: the ones of this library, and the ones that a host adds.</summary>
internal static class HomeFileKinds
{
    /// <summary>The kind whose target is a copy of the source.</summary>
    public const string Managed = "managed";

    /// <summary>The kind whose target is a copy that only the owner can read.</summary>
    public const string Private = "private";

    /// <summary>Returns the rule of every kind by its name.</summary>
    /// <param name="variables">The variables of the templates.</param>
    /// <param name="added">The kinds of the host.</param>
    /// <exception cref="ArgumentException">A kind of the host has no usable name, is <see langword="null"/>, or has the name of another kind.</exception>
    public static Dictionary<string, HomeFileRule> Rules(IReadOnlyDictionary<string, string> variables, IReadOnlyDictionary<string, IHomeFileKind> added)
    {
        ComputedFileKind copy = new(static context => context.Source);
        Dictionary<string, HomeFileRule> rules = new(StringComparer.Ordinal)
        {
            [Managed] = new(copy, HomeFileAccess.Readable),
            [Private] = new(copy, HomeFileAccess.OwnerOnly),
            ["create"] = new(copy, HomeFileAccess.OwnerOnly, KeepsExisting: true),
            ["template"] = new(new ComputedFileKind(context => TemplateText.Render(context.Source.Span, variables)), HomeFileAccess.Readable),
            ["merge-json"] = new(new ComputedFileKind(static context => JsonMembers.Merge(context.Installed, context.Source)), HomeFileAccess.OwnerOnly),
            ["line"] = new(new ComputedFileKind(static context => LineText.Ensure(context.Installed, context.Source)), HomeFileAccess.Kept),
        };
        foreach (var (name, kind) in added)
        {
            if (kind is null || !DeclarationRules.IsName(name, "-") || !rules.TryAdd(name, new HomeFileRule(kind, HomeFileAccess.OwnerOnly)))
            {
                throw new ArgumentException($"The kind {name} must have a name of its own, made of letters, digits, and -.", nameof(added));
            }
        }

        return rules;
    }
}
