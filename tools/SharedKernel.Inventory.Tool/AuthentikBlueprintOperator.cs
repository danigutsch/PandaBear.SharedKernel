using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Plans, applies and verifies the declared Authentik blueprint instances. Authentik imports a blueprint only when its file hash changes, so a
/// rotated <c>!Env</c> secret leaves the file byte-identical and the import is skipped; the apply call re-applies regardless. Because an accepted
/// call says only that the task ran, <c>apply</c> reads every instance back and fails unless each one ended successful. A declared instance that
/// does not exist is a failure, and undeclared instances beneath the prefix are reported and never touched.
/// </summary>
internal sealed class AuthentikBlueprintOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private readonly AuthentikSession session = new(openTransport, readSecret);

    /// <summary>Registers <c>plan</c>, <c>apply</c> and <c>verify</c> under <paramref name="parent"/>.</summary>
    internal static void AddCommands(Command parent, AuthentikBlueprintOperator? operation = null)
    {
        var worker = operation ?? new();
        foreach (var verb in new[] { "plan", "apply", "verify" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned Authentik declaration with a blueprints section and an API token reference." };
            var command = new Command(verb, verb switch
            {
                "plan" => "Read the blueprint instances and report which declared ones exist and how their last import ended. Exits 1 only when a declared instance is missing.",
                "apply" => "Re-apply every declared instance, read each back, and exit 1 unless every one ended successful. Never touches an undeclared instance.",
                _ => "Read the blueprint instances and exit 1 unless every declared instance exists and ended successful."
            }) { site };
            command.SetAction((args, ct) => worker.session.Run(args.InvocationConfiguration, args.GetRequiredValue(site), ("blueprints", static declared => declared.Blueprints is not null, AuthentikRole.Operator),
                (api, declared, token) => Execute(args.InvocationConfiguration.Output, api, declared.Blueprints!, verb, token), ct));
            parent.Subcommands.Add(command);
        }
    }

    private static async Task<int> Execute(TextWriter output, AuthentikApi api, AuthentikBlueprintDeclaration declaration, string verb, CancellationToken ct)
    {
        var live = (await api.List("managed/blueprints/", ct).ConfigureAwait(false)).Select(AuthentikBlueprint.From)
            .Where(blueprint => blueprint.Path.StartsWith(declaration.Prefix, StringComparison.Ordinal)).ToArray();
        var failures = 0;
        foreach (var path in declaration.Instances)
        {
            var found = live.FirstOrDefault(blueprint => blueprint.Path == path);
            failures += found is null ? await Report(output, $"FAIL {path}: no such blueprint instance", ct).ConfigureAwait(false)
                : verb == "apply" ? await Apply(output, api, found, ct).ConfigureAwait(false)
                : await Observe(output, found, verb, ct).ConfigureAwait(false);
        }

        foreach (var extra in live.Where(blueprint => !declaration.Instances.Contains(blueprint.Path)))
        {
            await output.WriteLineAsync($"NOTE {extra.Path}: instance is not declared (left alone)".AsMemory(), ct).ConfigureAwait(false);
        }

        var summary = failures == 0 ? $"OK {declaration.Instances.Count} blueprint(s) {verb switch { "apply" => "re-applied", "verify" => "verified", _ => "present" }}" : $"FAIL {failures} of {declaration.Instances.Count} declared blueprint(s) did not end successful";
        await output.WriteLineAsync(summary.AsMemory(), ct).ConfigureAwait(false);
        return failures == 0 ? 0 : 1;
    }

    private static async Task<int> Observe(TextWriter output, AuthentikBlueprint found, string verb, CancellationToken ct)
    {
        var healthy = found.IsSuccessful || verb == "plan";
        var label = verb == "plan" ? "FOUND" : healthy ? "OK  " : "FAIL";
        await output.WriteLineAsync($"{label} {found.Path}: {found.PrintableStatus}".AsMemory(), ct).ConfigureAwait(false);
        return healthy ? 0 : 1;
    }

    private static async Task<int> Apply(TextWriter output, AuthentikApi api, AuthentikBlueprint found, CancellationToken ct)
    {
        try
        {
            await api.Post($"managed/blueprints/{found.Id}/apply/", ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            return await Report(output, $"FAIL {found.Path}: apply refused{(ex.StatusCode is { } code ? $" (HTTP {(int)code})" : string.Empty)}", ct).ConfigureAwait(false);
        }

        // An accepted call says the task ran, not that the entries landed; a blueprint that fails to import leaves the old values in place.
        var state = AuthentikBlueprint.From(await api.Get($"managed/blueprints/{found.Id}/", ct).ConfigureAwait(false));
        return await Observe(output, state, "apply", ct).ConfigureAwait(false);
    }

    private static async Task<int> Report(TextWriter output, string line, CancellationToken ct)
    {
        await output.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
        return 1;
    }
}
