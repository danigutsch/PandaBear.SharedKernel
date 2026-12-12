using System.Xml.Linq;

namespace SharedKernel.Versioning.Tests.Component;

/// <summary>Builds a consumer project document with one property group for central-version tests.</summary>
internal static class ConsumerProjectDocument
{
    /// <summary>Returns a project whose only property group holds <paramref name="properties"/>.</summary>
    public static XDocument WithProperties(string properties) =>
        XDocument.Parse("<Project><PropertyGroup>" + properties + "</PropertyGroup></Project>");
}
