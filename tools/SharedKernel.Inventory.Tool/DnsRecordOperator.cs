using System.CommandLine;
using System.Text.Json;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Validates DNS command options and owns the short-lived administration session.</summary>
internal sealed class DnsRecordOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null,
    IExecutableResolver? executables = null, IProcessRunner? processes = null)
{
    /// <summary>Reads the declaration before opening either native transport.</summary>
    internal async Task<int> Run(InvocationConfiguration io, DnsRecordInvocation operation, CancellationToken ct)
    {
        var inventory = await TechnitiumRecordFile.ReadFile(operation.Path, ct).ConfigureAwait(false);
        if (inventory.TryGetError(out var invalid))
        {
            return InventoryCommandLine.Report(io.Error, invalid);
        }

        if (operation.Mode == "summary")
        {
            await io.Output.WriteLineAsync(DnsRecordReport.Summary(operation.Path, inventory.Value).ToJsonString().AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        try
        {
            var origin = Origin(operation.Origin);
            var password = Password(operation.PasswordEnvironment);
            if (origin is null || string.IsNullOrWhiteSpace(operation.User) || string.IsNullOrEmpty(password))
            {
                await io.Error.WriteLineAsync("Supply an HTTP(S) administration origin, username and populated password environment reference.".AsMemory(), ct).ConfigureAwait(false);
                return 1;
            }

            var reader = operation.Mode == "plan" ? null : AuthoritativeDnsReadback.Open(operation.Server, operation.Port, executables, processes);
            if (operation.Mode != "plan" && reader is null)
            {
                await io.Error.WriteLineAsync("Supply the authoritative listener IP and port and install BIND dig.".AsMemory(), ct).ConfigureAwait(false);
                return 1;
            }

            using var handler = (openTransport ?? Transport)();
            using var http = new HttpClient(handler) { BaseAddress = origin };
            var api = new TechnitiumApi(http);
            await api.Login(operation.User, password, ct).ConfigureAwait(false);
            try
            {
                return await DnsRecordReconciliation.Execute(io.Output, operation, inventory.Value, api, reader, ct).ConfigureAwait(false);
            }
            finally
            {
                await api.Logout(ct).ConfigureAwait(false);
            }
        }
        catch (TechnitiumPrivilegeRefusal refusal)
        {
            await io.Error.WriteLineAsync(refusal.Message.AsMemory(), ct).ConfigureAwait(false);
            return TechnitiumPrivilegeRefusal.ExitCode;
        }

        catch (Exception exception) when (IsOperationFailure(exception, ct))
        {
            await io.Error.WriteLineAsync("DNS reconciliation failed. Check administration access, the native response and the independent DNS listener.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>Validates an administration origin before sending its credential.</summary>
    internal static Uri? Origin(string? value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.AbsolutePath == "/"
            && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 ? uri : null;

    private string? Password(string? reference)
        => string.IsNullOrWhiteSpace(reference) || reference.Contains('=', StringComparison.Ordinal) ? null : (readSecret ?? SiteCustody.Read)(reference);

    /// <summary>Creates a direct, nonredirecting transport for one independent administration session.</summary>
    internal static HttpClientHandler Transport() => new() { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, CheckCertificateRevocationList = true };

    /// <summary>Identifies bounded native or protocol failures while preserving external cancellation.</summary>
    internal static bool IsOperationFailure(Exception error, CancellationToken ct)
        => error is HttpRequestException or InvalidDataException or IOException or JsonException or InvalidOperationException or ArgumentException or
            FormatException or OverflowException or TimeoutException || (error is OperationCanceledException && !ct.IsCancellationRequested);
}
