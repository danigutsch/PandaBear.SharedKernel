using System.CommandLine;
using SharedKernel.CommandLine;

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
    public static void AddCommands(Command parent, AuthentikBlueprintOperator? operation = null)
    {
        var worker = operation ?? new();
        DeclaredStateCommand.Add(parent, "Private versioned Authentik declaration with a blueprints section and an API token reference.",
        [
            new("plan", "Read the blueprint instances and report which declared ones exist and how their last import ended. Exits 1 only when a declared instance is missing."),
            new("apply", "Re-apply every declared instance, read each back, and exit 1 unless every one ended successful. Never touches an undeclared instance."),
            new("verify", "Read the blueprint instances and exit 1 unless every declared instance exists and ended successful."),
        ], async (args, verb, site, ct) => await worker.session.Run(args.InvocationConfiguration, site, ("blueprints", static declared => declared.Blueprints is not null, AuthentikRole.Operator),
            async (api, declared, token) => await Execute(args.InvocationConfiguration, api, declared.Blueprints!, verb, token).ConfigureAwait(false), ct).ConfigureAwait(false));
    }

    private static async Task<int> Execute(InvocationConfiguration io, AuthentikApi api, AuthentikBlueprintDeclaration declaration, string verb, CancellationToken ct)
    {
        var listed = await api.List("managed/blueprints/", ct).ConfigureAwait(false);
        var live = listed.Select(AuthentikBlueprint.From)
            .Where(blueprint => blueprint.Path.StartsWith(declaration.Prefix, StringComparison.Ordinal)).ToArray();
        var report = new SmokeReport(io, ct);
        var failures = 0;
        foreach (var path in declaration.Instances)
        {
            var found = live.FirstOrDefault(blueprint => blueprint.Path == path);
            if (found is not null && verb == "plan")
            {
                await io.Output.WriteLineAsync($"FOUND {found.Path}: {found.PrintableStatus}".AsMemory(), ct).ConfigureAwait(false);
                continue;
            }

            var verdict = found is null ? SmokeVerdict.Fail($"{path}: no such blueprint instance")
                : verb == "apply" ? await Apply(api, found, ct).ConfigureAwait(false)
                : Judge(found);
            failures += verdict.Passed ? 0 : 1;
            await report.Add(verdict).ConfigureAwait(false);
        }

        foreach (var extra in live.Where(blueprint => !declaration.Instances.Contains(blueprint.Path)))
        {
            await io.Output.WriteLineAsync($"NOTE {extra.Path}: instance is not declared (left alone)".AsMemory(), ct).ConfigureAwait(false);
        }

        await report.Add(failures == 0
            ? SmokeVerdict.Pass($"{declaration.Instances.Count} blueprint(s) {verb switch { "apply" => "re-applied", "verify" => "verified", _ => "present" }}")
            : SmokeVerdict.Fail($"{failures} of {declaration.Instances.Count} declared blueprint(s) did not end successful")).ConfigureAwait(false);
        return report.ExitCode;
    }

    private static SmokeVerdict Judge(AuthentikBlueprint found)
        => found.IsSuccessful ? SmokeVerdict.Pass($"{found.Path}: {found.PrintableStatus}") : SmokeVerdict.Fail($"{found.Path}: {found.PrintableStatus}");

    private static async Task<SmokeVerdict> Apply(AuthentikApi api, AuthentikBlueprint found, CancellationToken ct)
    {
        try
        {
            await api.Post($"managed/blueprints/{found.Id}/apply/", ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            return SmokeVerdict.Fail($"{found.Path}: apply refused{(ex.StatusCode is { } code ? $" (HTTP {(int)code})" : string.Empty)}");
        }

        // WHY: An accepted call says the task ran, not that the entries landed; a blueprint that fails to import leaves the old values in place.
        return Judge(AuthentikBlueprint.From(await api.Get($"managed/blueprints/{found.Id}/", ct).ConfigureAwait(false)));
    }
}
