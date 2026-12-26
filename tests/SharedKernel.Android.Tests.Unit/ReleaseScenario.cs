using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>Runs release checks and keeps their report.</summary>
internal sealed class ReleaseScenario : IDisposable
{
    private readonly InvariantStringWriter _output = new();

    /// <summary>Gets the report.</summary>
    public string Output => _output.ToString();

    /// <summary>Returns a policy with one GitHub app.</summary>
    public static string Policy(string releases, string want = "\"v2\"", string reject = "\"v3-beta\"", string settings = "\"includePrereleases\": false", string tag = @"^v\\d$") => $$"""
        {
          "version": 1,
          "apps": [{ "name": "PRIVATE app", "source": "https://github.com/example/app", "obtainium": { {{settings}} } }],
          "pins": { "PRIVATE app": { "tag": "{{tag}}", "title": "^App ", "asset": "app-[a-z0-9]+\\.apk", "want": [{{want}}], "reject": [{{reject}}], "releases": [{{releases}}] } }
        }
        """;

    /// <summary>Runs a check, with a network when there is a handler.</summary>
    public async Task<ReleaseCheckResult> Check(string policy, ReleaseSettings? settings = null, ReleaseServer? handler = null, bool hasDetails = false, TimeProvider? time = null)
    {
        using var client = handler is null ? null : new HttpClient(handler, disposeHandler: false);
        return await ReleaseCheck.Create(Encoding.UTF8.GetBytes(policy), settings ?? new ReleaseSettings(), hasDetails).Run(client, _output, time ?? TimeProvider.System, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose() => _output.Dispose();
}
