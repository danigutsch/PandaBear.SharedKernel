using System.CommandLine;
using System.Net;
using System.Text.Json.Nodes;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the normal controller against native HTTP messages and a separate authenticated owner operation.</summary>
internal sealed class HomeAssistantOnboardingFixture : IDisposable
{
    /// <summary>Authenticated configuration that matches the declaration and reports the loaded onboarding component.</summary>
    internal const string Desired = """{"latitude":42.34567,"longitude":-98.45678,"elevation":35,"country":"US","time_zone":"America/Chicago","components":["onboarding"]}""";
    /// <summary>Valid synthetic site declaration.</summary>
    internal const string Declaration = """
        version: 1
        endpoint: https://controller.test
        owner:
          username: emergency
          name: Declared site owner
          language: en
          passwordRef: OWNER_CREDENTIAL
        location:
          latitude: 42.34567
          longitude: -98.45678
          elevation: 35
          country: US
          time_zone: America/Chicago
        """;
    private readonly TemporaryDirectory directory = new();
    /// <summary>Scripted HTTP transport that records every request.</summary>
    internal readonly TestHttpMessageHandler Http = new();
    /// <summary>Owner sessions in call order, with the access token used and whether a location update was requested.</summary>
    internal readonly List<(string Token, bool Update)> Sessions = [];

    /// <summary>Queues the next HTTP response.</summary>
    internal void Reply(string body, HttpStatusCode code = HttpStatusCode.OK) => Http.EnqueueJson(code, body);

    /// <summary>Queues an onboarding status response with the named steps still pending.</summary>
    internal void Steps(params string[] pending)
    {
        var rows = new JsonArray();
        foreach (var step in new[] { "user", "core_config", "analytics", "integration" })
        {
            rows.Add(new JsonObject { ["step"] = step, ["done"] = !pending.Contains(step) });
        }

        Reply(rows.ToJsonString());
    }

    /// <summary>Queues a successful login flow and token exchange.</summary>
    internal void Login(string id)
    {
        Reply("""{"flow_id":"123abc"}""");
        Reply("""{"type":"create_entry","result":"private-code"}""");
        Exchange(id);
    }

    /// <summary>Queues a token exchange whose grants carry the given identifier.</summary>
    internal void Exchange(string id)
        => Reply(new JsonObject { ["access_token"] = "access-" + id, ["refresh_token"] = "refresh-" + id }.ToJsonString());

    /// <summary>Runs one command and rejects any transcript that discloses location, credential or grant values.</summary>
    internal async Task<(int ExitCode, string Output)> Run(string mode, string declaration = Declaration, string? password = "fixture-secret", bool owner = true)
    {
        var path = Path.Join(directory.Path, "private-location.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var parent = new Command("home-assistant");
        var operation = new HomeAssistantOnboarding(() => Http, reference => reference == "OWNER_CREDENTIAL" ? password : null, (_, token, update, _) =>
        {
            Sessions.Add((token, update));
            return owner ? Task.CompletedTask : Task.FromException(new InvalidDataException("private upstream error"));
        });
        HomeAssistantOnboarding.AddCommands(parent, operation);
        var cli = new RootCommand { parent };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await cli.Parse(["home-assistant", mode, "--site", path]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var value in new[] { "42.34567", "98.45678", "fixture-secret", "private", "access-", "refresh-" })
        {
            transcript.ShouldNotContain(value, StringComparison.Ordinal);
        }
        return (result, transcript);
    }

    /// <summary>Removes the temporary declaration and releases the transport.</summary>
    public void Dispose()
    {
        directory.Dispose();
        Http.Dispose();
    }
}
