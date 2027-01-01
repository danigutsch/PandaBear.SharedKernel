using System.Net.Http.Headers;

namespace SharedKernel.Forge.Forgejo.Tests.Unit;

/// <summary>The accounts of coding agents at a forge whose answers are queued by the test.</summary>
internal sealed class AgentAccountsScenario : IDisposable
{
    /// <summary>The name of the agent.</summary>
    public const string Name = "some-agent";

    /// <summary>The address of the agent.</summary>
    public const string Email = "some-agent@example.com";

    /// <summary>The answer of the forge for the agent.</summary>
    public const string Account = """{ "full_name": "some-agent (agent)", "email": "some-agent@example.com", "restricted": true, "is_admin": false }""";

    /// <summary>Gets the queued answers and the requests that were sent.</summary>
    public TestHttpMessageHandler Handler { get; } = new();

    /// <summary>Gets the accounts, as the administrator <c>site-admin</c>.</summary>
    public AgentAccounts Accounts => field ??= new AgentAccounts(Handler, new Uri("https://forge.example/"), new ProductInfoHeaderValue("test", "1"), "site-admin", "admin-secret", TimeProvider.System);

    /// <inheritdoc />
    public void Dispose()
    {
        Accounts.Dispose();
        Handler.Dispose();
    }
}
