namespace SharedKernel.AI;

/// <summary>Schema of a single response field.</summary>
internal sealed record LiteLlmSchemaProperty
{
    /// <summary>Creates a schema property with a single JSON schema type.</summary>
    public LiteLlmSchemaProperty(string type)
    {
        Type = type;
    }

    /// <summary>Creates a schema property that accepts any of several JSON schema types.</summary>
    public LiteLlmSchemaProperty(IReadOnlyList<string> type)
    {
        Type = type;
    }

    /// <summary>JSON schema type name, or a list of type names for nullable fields.</summary>
    public object Type { get; }
}
