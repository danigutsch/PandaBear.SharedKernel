using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>
/// A decrypted document with an obviously disposable token, and a home directory whose Git configuration names the only credential helper
/// that the real Git asks.
/// </summary>
internal sealed class GitCredentialsScenario : IDisposable
{
    /// <summary>The delivered value.</summary>
    public const string Secret = "disposable-token-7f3a";

    /// <summary>The file that records a delivery.</summary>
    public const string Receipt = ".local/state/example/git-credentials.json";

    /// <summary>The revision of the document.</summary>
    public const string Revision = "revision-1";

    /// <summary>The file that the helper of <see cref="WithStore"/> keeps credentials in.</summary>
    public const string Kept = "kept-credentials";

    /// <summary>The declared credential.</summary>
    public static readonly StoredCredential Forge = new("https://forge.example.invalid", "someone", "forge.token");

    private readonly List<PrivateDocument> _documents = [];

    /// <summary>Gets the home directory.</summary>
    public HomeScenario Home { get; } = new();

    /// <summary>Returns a document whose <c>forge.token</c> is a JSON value.</summary>
    public static string Document(string token) => $$"""{ "forge": { "token": {{token}} } }""";

    /// <summary>Creates the declaration.</summary>
    public static GitCredentialsDeclaration Declaration(params StoredCredential[] credentials) => new(Receipt, credentials);

    /// <summary>Gives the account a helper that keeps credentials in a file of the home directory.</summary>
    public GitCredentialsScenario WithStore() => WithHelper($"store --file {Home.PathOf(Kept)}");

    /// <summary>
    /// Gives the account one credential helper. The empty value before it drops the helpers of the machine that runs the test.
    /// </summary>
    public GitCredentialsScenario WithHelper(string helper)
    {
        _ = Home.WithInstalled(".gitconfig", $"[credential]\n\thelper =\n\thelper = {helper}\n");
        return this;
    }

    /// <summary>Creates the step for a document with the secret.</summary>
    public GitCredentialsStep Step() => Step($"\"{Secret}\"");

    /// <summary>Creates the step for a document with the given JSON value as the token.</summary>
    public GitCredentialsStep Step(string token, string? revision = Revision)
    {
        var document = PrivateDocument.Parse(Encoding.UTF8.GetBytes(Document(token)));
        _documents.Add(document);
        return new GitCredentialsStep(Declaration(Forge), document, Home.Home, revision);
    }

    /// <summary>Reports whether the last delivery covers a revision.</summary>
    public async Task<bool> IsDelivered(string revision) =>
        await GitCredentialsStep.IsDelivered(Declaration(Forge), Home.Home, revision, TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public void Dispose()
    {
        _documents.ForEach(static document => document.Dispose());
        Home.Dispose();
    }
}
