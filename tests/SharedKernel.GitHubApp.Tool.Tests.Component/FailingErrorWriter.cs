using System.Text;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>A standard error that takes nothing, such as one that leads to a full device.</summary>
internal sealed class FailingErrorWriter : TextWriter
{
    /// <summary>Gets the number of attempts to write.</summary>
    public int Attempts { get; private set; }

    /// <inheritdoc />
    public override Encoding Encoding => Encoding.UTF8;

    /// <inheritdoc />
    public override void Write(char value)
    {
        Attempts++;
        throw new IOException("No space left on device");
    }
}
