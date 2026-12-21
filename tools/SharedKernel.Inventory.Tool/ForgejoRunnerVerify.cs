using System.CommandLine;
using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads, without changing anything, whether the declared runners can pick up work: registered once under the declared name, offering exactly the declared
/// labels, visible to every repository they must serve. The status the forge reports is printed and never decides the exit code: the forge marks a runner
/// offline after a minute without a runner call, and a busy runner whose job prints nothing for a minute reads offline.
/// </summary>
internal static class ForgejoRunnerVerify
{
    /// <summary>Checks every registration, then reports repositories with Actions that no registration declares.</summary>
    public static async Task<int> Run(InvocationConfiguration io, ForgejoRunnerApi api, ForgejoRunnersDeclaration declaration, CancellationToken ct)
    {
        var report = new SmokeReport(io, ct);
        foreach (var registration in declaration.Registrations)
        {
            var problems = await Check(io.Output, report, api, registration, ct).ConfigureAwait(false);
            foreach (var problem in problems)
            {
                await report.Add(SmokeVerdict.Fail(ForgejoOutputText.Clean($"{registration.Display}: {problem}"))).ConfigureAwait(false);
            }
        }

        var declared = declaration.Registrations.SelectMany(static entry => entry.Serves).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var enabled = await api.ActionsRepositories(ct).ConfigureAwait(false);
        var undeclared = enabled.Where(name => !declared.Contains(name)).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (undeclared.Length > 0)
        {
            await report.Add(SmokeVerdict.Fail(ForgejoOutputText.Clean($"{string.Join(", ", undeclared)} has Actions enabled and is not under serves of any registration. Its jobs compete for the same runner slots and appear in no declared queue. Declare it, or turn its Actions off."))).ConfigureAwait(false);
        }

        return report.ExitCode;
    }

    private static async Task<List<string>> Check(TextWriter output, SmokeReport report, ForgejoRunnerApi api, ForgejoRunnerRegistration registration, CancellationToken ct)
    {
        var problems = new List<string>();
        if (registration.Labels.Count == 0)
        {
            return ["the declaration lists no labels to compare."];
        }

        if (registration.IsUser && registration.Serves.Count == 0)
        {
            return ["a user runner is read through a served repository, and the declaration lists none."];
        }

        var rows = registration.IsUser ? await api.Visible(registration.Serves[0], ct).ConfigureAwait(false) : await api.Runners(registration.Scope, ct).ConfigureAwait(false);
        var found = rows.Where(row => ForgejoApi.OptionalText(row, "name") == registration.Name).ToArray();
        if (found.Length != 1)
        {
            var others = Names(rows);
            return [found.Length == 0
                ? $"no runner with that name is registered. Registered there: {others}. Until one is, every job queues rather than fails."
                : $"{found.Length.ToString(CultureInfo.InvariantCulture)} runners carry that name, so which one a job reaches is ambiguous. Mint again: it deletes every row of that name first."];
        }

        var status = ForgejoApi.OptionalText(found[0], "status") is { Length: > 0 } reported ? reported : "unknown";
        var labels = Labels(found[0]);
        if (status == "offline")
        {
            await output.WriteLineAsync(ForgejoOutputText.Clean($"NOTE {registration.Name}: the forge reports 'offline'. That is a one-minute timer on the last runner call, not a verdict: a busy runner whose job prints nothing for a minute reads the same. A job that is never claimed is the signal that matters.").AsMemory(), ct).ConfigureAwait(false);
        }

        var missing = registration.Labels.Except(labels, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var extra = labels.Except(registration.Labels, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (missing.Length + extra.Length > 0)
        {
            problems.Add($"offers labels [{string.Join(", ", labels.Order(StringComparer.Ordinal))}], the declaration has [{string.Join(", ", registration.Labels.Order(StringComparer.Ordinal))}]; missing [{string.Join(", ", missing)}], extra [{string.Join(", ", extra)}]. A missing label queues jobs forever; an extra one means the runner accepts work nobody reviewed.");
        }

        foreach (var repository in registration.Serves)
        {
            var visible = await api.Visible(repository, ct).ConfigureAwait(false);
            if (!visible.Any(candidate => ForgejoApi.OptionalText(candidate, "name") == registration.Name))
            {
                problems.Add($"{repository} sees no runner called {registration.Name} (visible there: {Names(visible)}). Each owner needs its own registration; an organization runner does not serve a user-owned repository, and its jobs would queue until they are cancelled.");
            }
        }

        if (problems.Count == 0)
        {
            await report.Add(SmokeVerdict.Pass(ForgejoOutputText.Clean($"{registration.Display}: status {status}, labels [{string.Join(", ", labels.Order(StringComparer.Ordinal))}], version {(ForgejoApi.OptionalText(found[0], "version") is { Length: > 0 } version ? version : "unknown")}, visible to {registration.Serves.Count.ToString(CultureInfo.InvariantCulture)} declared repositories"))).ConfigureAwait(false);
        }

        return problems;
    }

    private static string Names(IReadOnlyList<JsonObject> rows)
        => rows.Count == 0 ? "nothing" : string.Join(", ", rows.Select(static row => ForgejoApi.OptionalText(row, "name")).Order(StringComparer.Ordinal));

    private static string[] Labels(JsonObject row)
        => row["labels"] switch
        {
            null => [],
            JsonArray array when array.All(static item => item is JsonValue value && value.TryGetValue<string>(out _)) => [.. array.Select(static item => item!.GetValue<string>()).Distinct(StringComparer.Ordinal)],
            _ => throw new InvalidDataException("The runner labels are not in the documented shape.")
        };
}
