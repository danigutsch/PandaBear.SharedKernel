using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The Forgejo endpoints that register, list and delete Actions runners and that list the jobs waiting for them.</summary>
internal sealed class ForgejoRunnerApi(ForgejoApi api)
{
    private const string TemporaryTokenName = "runner-register";

    /// <summary>Lists the runners of one owner scope.</summary>
    /// <exception cref="InvalidDataException">The answer is not a list of runners.</exception>
    internal async Task<IReadOnlyList<JsonObject>> Runners(string scope, CancellationToken ct) => await api.List(scope, ct).ConfigureAwait(false);

    /// <summary>Lists the runners that a repository can use, whether registered for it, its owner or the instance.</summary>
    /// <exception cref="InvalidDataException">The answer is not a list of runners.</exception>
    internal async Task<IReadOnlyList<JsonObject>> Visible(string repository, CancellationToken ct)
    {
        var (owner, name) = Split(repository);
        return await api.Array($"repos/{owner}/{name}/actions/runners?visible=true", ct).ConfigureAwait(false);
    }

    /// <summary>Deletes one runner row.</summary>
    internal async Task Delete(string scope, long id, CancellationToken ct) => await api.Send(HttpMethod.Delete, $"{scope}/{id.ToString(CultureInfo.InvariantCulture)}", null, ct).ConfigureAwait(false);

    /// <summary>Registers a runner and returns the identifier and the token that the forge shows once.</summary>
    /// <exception cref="InvalidDataException">The answer has no identifier or no token.</exception>
    internal async Task<(string Uuid, string Token)> Register(string scope, string name, CancellationToken ct)
    {
        var answer = await api.Send(HttpMethod.Post, scope, new JsonObject { ["name"] = name }, ct).ConfigureAwait(false) as JsonObject ?? throw new InvalidDataException("The registration returned no pair.");
        return (ForgejoApi.Text(answer, "uuid"), ForgejoApi.Text(answer, "token"));
    }

    /// <summary>Creates a token for <paramref name="user"/> that can only write that user's own settings, which is what registering a user runner needs.</summary>
    /// <exception cref="InvalidDataException">The answer has no token or identifier.</exception>
    internal async Task<(long Id, string Secret)> CreateTemporaryToken(string user, CancellationToken ct)
    {
        var body = new JsonObject { ["name"] = TemporaryTokenName, ["scopes"] = new JsonArray("write:user") };
        var answer = await api.Send(HttpMethod.Post, $"admin/users/{Uri.EscapeDataString(user)}/tokens", body, ct).ConfigureAwait(false) as JsonObject ?? throw new InvalidDataException("The token answer is not an object.");
        return (answer["id"] is JsonValue { } id && id.TryGetValue<long>(out var number) && number > 0 ? number : throw new InvalidDataException("The token has no identifier."), ForgejoApi.Text(answer, "sha1"));
    }

    /// <summary>Deletes the temporary token.</summary>
    internal async Task DeleteTemporaryToken(string user, long id, CancellationToken ct)
        => await api.Send(HttpMethod.Delete, $"admin/users/{Uri.EscapeDataString(user)}/tokens/{id.ToString(CultureInfo.InvariantCulture)}", null, ct).ConfigureAwait(false);

    /// <summary>Lists the jobs that are waiting or running anywhere on the instance, as the first page; Forgejo answers JSON <c>null</c> when there is none, and any job decides the question.</summary>
    /// <exception cref="InvalidDataException">The answer is not a list of jobs.</exception>
    internal async Task<IReadOnlyList<JsonObject>> Jobs(CancellationToken ct) => await api.ArrayOrNone("admin/actions/runners/jobs", ct).ConfigureAwait(false);

    /// <summary>Returns the <c>owner/name</c> of every repository that has Actions enabled.</summary>
    /// <exception cref="InvalidDataException">The answer is not a repository search result.</exception>
    internal async Task<IReadOnlyList<string>> ActionsRepositories(CancellationToken ct)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var enabled = new List<string>();
        for (var page = 1; page <= 200; page++)
        {
            var answer = await api.Send(HttpMethod.Get, $"repos/search?limit=50&page={page.ToString(CultureInfo.InvariantCulture)}", null, ct).ConfigureAwait(false) as JsonObject;
            var data = answer?["data"] as JsonArray ?? throw new InvalidDataException("The repository search is not in the documented shape.");
            var added = false;
            foreach (var repository in data.Select(static item => item as JsonObject ?? throw new InvalidDataException("The repository search is not in the documented shape.")))
            {
                var name = ForgejoApi.Text(repository, "full_name");
                if (seen.Add(name))
                {
                    added = true;
                    if (repository["has_actions"] is JsonValue flag && flag.TryGetValue<bool>(out var on) && on)
                    {
                        enabled.Add(name);
                    }
                }
            }

            // An empty page ends the list; so does a page of repositories already seen, which is what an instance that ignores page= answers.
            if (!added)
            {
                return enabled;
            }
        }

        throw new InvalidDataException("The repository search spans more pages than the tool reads; nothing was concluded from a partial list.");
    }

    private static (string Owner, string Name) Split(string repository)
    {
        var parts = repository.Split('/');
        return (Uri.EscapeDataString(parts[0]), Uri.EscapeDataString(parts[1]));
    }
}
