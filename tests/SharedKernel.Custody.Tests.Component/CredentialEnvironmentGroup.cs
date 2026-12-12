namespace SharedKernel.Custody.Tests.Component;

/// <summary>
/// Runs the tests that read or set the fixture credentials in the process environment one after another, so no test sees the value
/// of another.
/// </summary>
[CollectionDefinition(Name)]
public sealed class CredentialEnvironmentGroup
{
    /// <summary>The collection name.</summary>
    public const string Name = "Credential environment";
}
