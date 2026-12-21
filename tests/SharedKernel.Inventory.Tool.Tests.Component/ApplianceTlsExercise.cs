namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Opens a root bundle and drives a request through the handler that it configures.</summary>
internal static class ApplianceTlsExercise
{
    /// <summary>Writes the authority to a bundle file and opens the trust that it declares.</summary>
    /// <param name="directory">The directory that holds the bundle.</param>
    /// <param name="pem">The authority certificates.</param>
    public static async Task<ApplianceCertificateTrust> Open(TemporaryDirectory directory, string pem)
    {
        var path = Path.Join(directory.Path, "bundle.pem");
        await File.WriteAllTextAsync(path, pem, TestContext.Current.CancellationToken);
        return ApplianceCertificateTrust.Open(path);
    }

    /// <summary>Requests the root of a loopback HTTPS server through the trust's handler.</summary>
    /// <param name="trust">The trust under test.</param>
    /// <param name="port">The server's port.</param>
    public static async Task<HttpResponseMessage> Get(ApplianceCertificateTrust trust, int port)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://127.0.0.1:{port}/");
        return await trust.Invoker!.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Requires that the handshake is refused.</summary>
    /// <param name="trust">The trust under test.</param>
    /// <param name="port">The server's port.</param>
    public static async Task Refused(ApplianceCertificateTrust trust, int port)
    {
        Func<Task> request = async () =>
        {
            var response = await Get(trust, port);
            response.Dispose();
        };
        await request.ShouldThrow<HttpRequestException>();
    }
}
