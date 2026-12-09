using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Secrets;

namespace SharedKernel.ServiceRecovery;

/// <summary>Addresses already-created Compose containers by native ID and verifies their storage before use.</summary>
internal sealed class RecoveryDocker(RecoveryDeployment deployment, IToolRunner runner, string executable)
{
    private static readonly string[] EnvironmentNames = ["HOME", "PATH", "USER", "XDG_RUNTIME_DIR", "DOCKER_HOST", "DOCKER_CONFIG", "SSH_AUTH_SOCK"];
    private readonly Dictionary<string, string> _environment = EnvironmentNames.Where(name => Environment.GetEnvironmentVariable(name) is not null)
        .ToDictionary(name => name, name => Environment.GetEnvironmentVariable(name)!, StringComparer.Ordinal);

    /// <summary>Builds an isolated streaming process for the native lock.</summary>
    internal ProcessStartInfo StartInfo(string[] args)
    {
        var start = new ProcessStartInfo(executable) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false };
        start.Environment.Clear();
        foreach (var item in _environment)
        {
            start.Environment[item.Key] = item.Value;
        }

        foreach (var arg in Arguments(args))
        {
            start.ArgumentList.Add(arg);
        }

        return start;
    }

    private string[] Arguments(string[] args) => deployment.Context is { } context ? ["--context", context, .. args] : args;

    /// <summary>Runs a native operation and returns its bounded output.</summary>
    /// <exception cref="RecoveryException">The selected source, target or native operation did not satisfy the recovery preconditions.</exception>
    internal async Task<string> Run(CancellationToken ct, params string[] args) => await RunInput(default, args, ct).ConfigureAwait(false);

    /// <summary>Sends private input over a pipe and reports failures without native diagnostics.</summary>
    /// <exception cref="RecoveryException">The native command failed.</exception>
    internal async Task<string> RunInput(ReadOnlyMemory<byte> input, string[] args, CancellationToken ct)
    {
        using var result = await runner.Run(new ToolRequest(executable, Arguments(args), _environment, input), ct).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new RecoveryException($"The native container operation {args[0]} failed.");
        }

        return result.StandardOutput.RevealUtf8().Trim();
    }

    /// <summary>Checks the existing Compose identity and configured bind mounts.</summary>
    /// <exception cref="RecoveryException">The selected source, target or native operation did not satisfy the recovery preconditions.</exception>
    internal async Task<string> Container(string service, IReadOnlyDictionary<string, string> mounts, CancellationToken ct)
    {
        var id = await Run(ct, "compose", "--project-name", deployment.Project, "--file", deployment.ComposeFile, "ps", "--all", "--quiet", service).ConfigureAwait(false);
        if (id is not { Length: >= 12 and <= 64 } || !id.All(char.IsAsciiHexDigitLower))
        {
            throw new RecoveryException("The selected Compose service must own one existing container.");
        }

        var actualProject = await Inspect(id, "{{index .Config.Labels \"com.docker.compose.project\"}}", ct).ConfigureAwait(false);
        var actualService = await Inspect(id, "{{index .Config.Labels \"com.docker.compose.service\"}}", ct).ConfigureAwait(false);
        var volumes = JsonNode.Parse(await Inspect(id, "{{json .Mounts}}", ct).ConfigureAwait(false))!.AsArray();
        if (actualProject != deployment.Project || actualService != service || mounts.Any(mount => !volumes.Any(volume =>
            (string?)volume?["Type"] == "bind" && (string?)volume["Destination"] == mount.Key && (string?)volume["Source"] == mount.Value)))
        {
            throw new RecoveryException("The existing container does not match the selected site, project and bind mounts.");
        }

        return id;
    }

    /// <summary>Resolves the reviewed digest on the daemon and confirms the existing container uses that image.</summary>
    /// <exception cref="RecoveryException">The selected service does not use exactly one reviewed image from the expected repository.</exception>
    internal async Task<string> CheckImage(string id, string service, string repository, CancellationToken ct)
    {
        var images = await Run(ct, "compose", "--project-name", deployment.Project, "--file", deployment.ComposeFile, "config", "--images", service).ConfigureAwait(false);
        var prefix = repository + "@sha256:";
        var matches = images.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Where(image => image.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (matches.Length != 1 || matches[0].Length != prefix.Length + 64 || !matches[0][prefix.Length..].All(char.IsAsciiHexDigitLower))
        {
            throw new RecoveryException("The selected service requires one reviewed image pinned by digest.");
        }

        var expected = await Run(ct, "image", "inspect", "--format", "{{.Id}}", matches[0]).ConfigureAwait(false);
        var actual = await Inspect(id, "{{.Image}}", ct).ConfigureAwait(false);
        var digest = expected.StartsWith("sha256:", StringComparison.Ordinal) ? expected[7..] : expected;
        var observed = actual.StartsWith("sha256:", StringComparison.Ordinal) ? actual[7..] : actual;
        if (digest.Length != 64 || !digest.All(char.IsAsciiHexDigitLower) || digest != observed)
        {
            throw new RecoveryException("The deployed container uses a different image from the reviewed artifact.");
        }

        return actual;
    }

    /// <summary>Runs a native operation and returns its bounded output.</summary>
    internal async Task<string> Inspect(string id, string format, CancellationToken ct) => await Run(ct, "inspect", "--type", "container", "--format", format, id).ConfigureAwait(false);

    /// <summary>Runs a native operation and returns its bounded output.</summary>
    internal async Task<string> Sql(string id, string database, string statement, CancellationToken ct) => await Run(ct, "exec", id, "sh", "-c",
        "export PGPASSWORD=\"$POSTGRES_PASSWORD\"; exec psql -X -qAt -v ON_ERROR_STOP=1 -w -U postgres --dbname=\"$1\" --command=\"$2\"", "recovery", database, statement).ConfigureAwait(false);

    /// <summary>Requires an explicit native PostgreSQL boolean observation.</summary>
    internal async Task<bool> Boolean(string id, string database, string statement, CancellationToken ct) =>
        ParseBoolean(await Sql(id, database, statement, ct).ConfigureAwait(false), "t", "f");

    /// <summary>Refuses absent or unrecognized observations at recovery decision points.</summary>
    /// <exception cref="RecoveryException">The observed response did not contain either expected complete value.</exception>
    internal static bool ParseBoolean(string response, string yes, string no)
    {
        if (response != yes && response != no)
        {
            throw new RecoveryException("The native state observation was incomplete.");
        }

        return response == yes;
    }

    /// <summary>Requires a complete native table header even when no transaction helper exists.</summary>
    /// <exception cref="RecoveryException">The daemon did not return valid helper identities.</exception>
    internal async Task<string[]> Helpers(string label, CancellationToken ct)
    {
        var table = await Run(ct, "ps", "--all", "--no-trunc", "--filter", "label=" + label, "--format", "table {{.ID}}").ConfigureAwait(false);
        var rows = table.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (rows.Length == 0 || rows[0] != "CONTAINER ID" || rows.Skip(1).Any(id => id.Length != 64 || !id.All(char.IsAsciiHexDigitLower)))
        {
            throw new RecoveryException("The native transaction helper observation was incomplete.");
        }

        return rows[1..];
    }

    /// <summary>Authenticates to the selected container and computes the returned Git blob and content digest.</summary>
    /// <exception cref="ArgumentException">The supplied API credential or selection is invalid.</exception>
    /// <exception cref="RecoveryException">The selected source, target or native operation did not satisfy the recovery preconditions.</exception>
    internal async Task<string> ReadBlob(string id, ForgejoBackupPolicy policy, string token, CancellationToken ct)
    {
        if (token.Length is not (40 or 64) || !token.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException("Supply the API readback token from its independent declared selector.", nameof(token));
        }

        var auth = Encoding.UTF8.GetBytes("header = \"Authorization: token " + token + "\"\n");
        try
        {
            var repository = string.Join('/', policy.Repository.Split('/').Select(Uri.EscapeDataString));
            var path = string.Join('/', policy.Path.Split('/').Select(Uri.EscapeDataString));
            var url = "http://127.0.0.1:3000/api/v1/repos/" + repository;
            var details = JsonNode.Parse(await Fetch(url).ConfigureAwait(false));
            if ((bool?)details?["private"] != true)
            {
                throw new RecoveryException("The readback repository must be private.");
            }

            var blob = JsonNode.Parse(await Fetch(url + "/contents/" + path).ConfigureAwait(false));
            var sha = (string?)blob?["sha"];
            if ((string?)blob?["type"] != "file" || sha is not { Length: 40 or 64 } || !sha.All(char.IsAsciiHexDigitLower))
            {
                throw new RecoveryException("The protected API did not return a Git blob.");
            }

            var data = Convert.FromBase64String((string?)blob["content"] ?? throw new RecoveryException("The protected API did not return file content."));
            try
            {
                return sha + ":" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data));
            }
            finally
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(data);
            }

            async Task<string> Fetch(string address) => await RunInput(auth, ["exec", "-i", id, "curl", "--disable", "--noproxy", "*", "--fail", "--silent", "--max-time", "15",
                "--proto", "=http", "--config", "-", "--url", address], ct).ConfigureAwait(false);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(auth);
        }
    }
}
