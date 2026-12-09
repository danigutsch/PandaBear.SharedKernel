using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads telemetry through the declared host listener or the verified container's private network namespace.</summary>
internal static class TelemetryReadback
{
    /// <summary>Checks the native health body and either a PromQL sample or the anonymous LogSQL challenge.</summary>
    internal static async Task<bool> Check(IProcessRunner observer, InventoryHost host, InventoryService service, string container, CancellationToken token)
    {
        var metrics = service is VictoriaMetricsService;
        var endpoint = metrics ? ((VictoriaMetricsService)service).Http : ((VictoriaLogsService)service).Http;
        var address = endpoint is null ? "127.0.0.1" : host.Addresses.Single(entry => entry.NetworkId == endpoint.Network).Value;
        var port = endpoint?.Port ?? (metrics ? 8428 : 9428);
        var url = new UriBuilder("http", address, port).Uri;
        var pid = endpoint is null ? await ProcessId(observer, container, token).ConfigureAwait(false) : null;
        if (endpoint is null && pid is null)
        {
            return false;
        }

        var health = await Get("health", ["--fail"]).ConfigureAwait(false);
        if (health.IsFailure || health.Value != "OK")
        {
            return false;
        }

        var result = metrics
            ? await Get("api/v1/query?query=vector%281%29", ["--fail"]).ConfigureAwait(false)
            : await Get("select/logsql/query?query=%2A&limit=1", ["--output", "/dev/null", "--write-out", "%{http_code}"]).ConfigureAwait(false);
        return result.IsSuccess && (metrics ? PrometheusSample(result.Value) : result.Value == "401")
            && (pid is null || pid == await ProcessId(observer, container, token).ConfigureAwait(false));

        async Task<Result<string>> Get(string path, string[] flags)
        {
            string[] args = ["--noproxy", "*", "--silent", "--max-time", "10", .. flags, new Uri(url, path).AbsoluteUri];
            return await (pid is null ? ServiceGuest.Read(observer, "/usr/bin/curl", args, token)
                : ServiceGuest.Read(observer, "/usr/bin/nsenter", ["--target", pid, "--net", "--", "/usr/bin/curl", .. args], token)).ConfigureAwait(false);
        }
    }

    /// <summary>Confirms the supplied explicit-apply credential can read the protected service without retaining any records.</summary>
    internal static async Task<bool> Authenticate(ServiceGuest guest, InventoryHost host, VictoriaLogsService service, string container, ServicePasswords passwords, CancellationToken token)
    {
        var pid = service.Http is null ? await ProcessId(guest.Observer, container, token).ConfigureAwait(false) : null;
        if (service.Http is null && pid is null)
        {
            return false;
        }

        var address = service.Http is { } http ? host.Addresses.Single(entry => entry.NetworkId == http.Network).Value : "127.0.0.1";
        var url = new UriBuilder("http", address, service.Http?.Port ?? 9428, "/select/logsql/query") { Query = "query=%2A&limit=1" }.Uri.AbsoluteUri;
        string[] curl = ["--config", "-", "--noproxy", "*", "--silent", "--fail", "--max-time", "10", "--output", "/dev/null", url];
        var command = pid is null ? HostCommandLine.Command("/usr/bin/curl", curl)
            : HostCommandLine.Command("/usr/bin/nsenter", ["--target", pid, "--net", "--", "/usr/bin/curl", .. curl]);
        var header = passwords.ForLogs(service);
        try
        {
            var result = await guest.Send(command, header, token).ConfigureAwait(false);
            return result.IsSuccess && (pid is null || pid == await ProcessId(guest.Observer, container, token).ConfigureAwait(false));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(header);
        }
    }

    private static async Task<string?> ProcessId(IProcessRunner observer, string container, CancellationToken token)
    {
        var result = await ServiceGuest.Read(observer, "/usr/bin/docker", ["inspect", "--format", "{{.State.Pid}}", container], token).ConfigureAwait(false);
        return result.IsSuccess && int.TryParse(result.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && pid > 1
            ? pid.ToString(CultureInfo.InvariantCulture) : null;
    }

    private static bool PrometheusSample(string response)
    {
        try
        {
            using var json = JsonDocument.Parse(response);
            var root = json.RootElement;
            var data = root.GetProperty("data");
            var result = data.GetProperty("result");
            if (root.GetProperty("status").GetString() != "success" || data.GetProperty("resultType").GetString() != "vector" || result.GetArrayLength() != 1)
            {
                return false;
            }

            var sample = result[0].GetProperty("value");
            return sample.GetArrayLength() == 2 && sample[0].TryGetDouble(out var timestamp) && double.IsFinite(timestamp) && timestamp > 0 && sample[1].GetString() == "1";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return false;
        }
    }
}
