using System.Text;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>A standard input that records whether the tool opened it.</summary>
internal sealed class RecordedInput(string content)
{
    /// <summary>Gets a value indicating whether the input was opened.</summary>
    public bool IsOpened { get; private set; }

    /// <summary>Opens the input.</summary>
    public Stream Open()
    {
        IsOpened = true;
        return new MemoryStream(Encoding.UTF8.GetBytes(content));
    }
}
