using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>UTF-8 without a byte order mark that names itself <c>UTF-8</c> in an XML declaration, the way property lists are conventionally written.</summary>
internal sealed class PlistEncoding : UTF8Encoding
{
    /// <summary>Creates the encoding.</summary>
    internal PlistEncoding()
        : base(false)
    {
    }

    /// <inheritdoc/>
    public override string WebName => "UTF-8";
}
