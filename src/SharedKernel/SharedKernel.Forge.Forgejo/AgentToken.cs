namespace SharedKernel.Forge.Forgejo;

/// <summary>An access token that the forge has just created.</summary>
/// <param name="id">The id of the token at the forge.</param>
/// <param name="value">The secret value.</param>
public sealed class AgentToken(long id, string value)
{
    /// <summary>Gets the id of the token at the forge.</summary>
    public long Id { get; } = id;

    /// <summary>Gets the secret value. This is a class and not a record, so that no text of it holds the value.</summary>
    public string Value { get; } = value;
}
