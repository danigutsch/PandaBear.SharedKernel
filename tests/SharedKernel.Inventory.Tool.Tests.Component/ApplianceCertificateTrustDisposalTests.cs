namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins that disposing the trust ends the handler that it handed out.</summary>
public sealed class ApplianceCertificateTrustDisposalTests
{
    [Fact]
    public async Task A_disposed_trust_no_longer_sends_requests()
    {
        // Arrange
        using var pki = new EndpointPki("fixture-root", TimeProvider.System.GetUtcNow());
        using var directory = new TemporaryDirectory();
        var trust = await ApplianceTlsExercise.Open(directory, pki.AuthorityPem);
        var invoker = trust.Invoker!;
        trust.Dispose();
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://127.0.0.1:1/");

        // Act
        Func<Task> send = async () => await invoker.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        await send.ShouldThrow<ObjectDisposedException>();
    }
}
