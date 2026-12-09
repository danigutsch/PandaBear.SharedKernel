namespace SharedKernel.Inventory.Tool;

/// <summary>One way that a stack breaks the parity contract.</summary>
/// <param name="Stack">The stack directory name.</param>
/// <param name="Service">The service, or <see langword="null"/> when the finding is about the stack.</param>
/// <param name="Error">What is wrong.</param>
internal sealed record ImageParityFinding(string Stack, string? Service, string Error)
{
    /// <summary>Gets the <c>stack</c> or <c>stack/service</c> that the verdict names.</summary>
    internal string Where => Service is null ? Stack : $"{Stack}/{Service}";
}
