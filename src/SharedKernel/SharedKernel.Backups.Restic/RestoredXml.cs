using System.Xml.Linq;

namespace SharedKernel.Backups.Restic;

/// <summary>Reads the elements and attributes of a restored XML file. Names are compared without their namespace.</summary>
internal static class RestoredXml
{
    /// <summary>Returns the child elements that a segment names, or the attribute of a segment that starts with <c>@</c>.</summary>
    public static IEnumerable<XObject> Children(XObject node, string segment) => node switch
    {
        XElement element when segment[0] == RestoredMember.Attribute => Attributes(element).Where(attribute => attribute.Name.LocalName == segment[1..]),
        XContainer container => container.Elements().Where(element => segment == RestoredMember.Any || element.Name.LocalName == segment),
        _ => [],
    };

    /// <summary>Returns the value of an element or an attribute. Only an element without child elements has a text.</summary>
    public static RestoredValue Value(XObject node) => node switch
    {
        XAttribute attribute => Text(attribute.Value),
        XElement { HasElements: false } element when !Attributes(element).Any() => Text(element.Value),
        XElement element => new RestoredValue(true, element.HasElements ? null : element.Value),
        _ => default,
    };

    private static RestoredValue Text(string text) => new(!string.IsNullOrWhiteSpace(text), text);

    private static IEnumerable<XAttribute> Attributes(XElement element) => element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration);
}
