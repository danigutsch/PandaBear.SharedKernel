namespace SharedKernel.Inventory.Tool;

/// <summary>One TLS endpoint whose certificate is proven.</summary>
/// <param name="Host">The DNS name or address that the tool connects to.</param>
/// <param name="Port">The TCP port.</param>
/// <param name="Name">The name that is sent as the server name and that the certificate must cover.</param>
/// <param name="RenewerLog">The renewer whose recent log is judged, or <see langword="null"/> when no renewer is proven.</param>
internal sealed record EndpointCertificateTarget(string Host, int Port, string Name, EndpointRenewerLog? RenewerLog)
{
    /// <summary>Gets the endpoint as printed in a verdict.</summary>
    internal string Label => $"{Host}:{EndpointDeclaration.Number(Port)} ({Name})";
}
