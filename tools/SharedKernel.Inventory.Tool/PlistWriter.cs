using System.Globalization;
using System.Xml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Writes an Apple property list in the layout of the legacy generator: one tab per level, keys in ordinal order, the declaration and document type written but never processed, and a line feed after every line.</summary>
internal static class PlistWriter
{
    private const string PublicId = "-//Apple//DTD PLIST 1.0//EN";
    private const string SystemId = "http://www.apple.com/DTDs/PropertyList-1.0.dtd";

    /// <summary>Serializes <paramref name="root"/>, whose values are strings, integers, booleans, lists and further dictionaries.</summary>
    /// <param name="root">The top-level dictionary.</param>
    /// <returns>The UTF-8 bytes without a byte order mark.</returns>
    /// <exception cref="ArgumentException">A string holds a character that XML cannot carry.</exception>
    /// <exception cref="NotSupportedException">A value has a type that a property list cannot hold here.</exception>
    internal static byte[] Write(SortedDictionary<string, object> root)
    {
        using var stream = new MemoryStream();
        var settings = new XmlWriterSettings { Encoding = new PlistEncoding(), OmitXmlDeclaration = false, Indent = false, NewLineChars = "\n", CheckCharacters = true, CloseOutput = false };
        using (var writer = XmlWriter.Create(stream, settings))
        {
            writer.WriteStartDocument();
            writer.WriteWhitespace("\n");
            writer.WriteDocType("plist", PublicId, SystemId, null);
            writer.WriteWhitespace("\n");
            writer.WriteStartElement("plist");
            writer.WriteAttributeString("version", "1.0");
            writer.WriteWhitespace("\n");
            Value(writer, root, 0);
            writer.WriteEndElement();
            writer.WriteWhitespace("\n");
        }

        return stream.ToArray();
    }

    private static void Value(XmlWriter writer, object value, int level)
    {
        writer.WriteWhitespace(new string('\t', level));
        switch (value)
        {
            case string text:
                writer.WriteElementString("string", text);
                break;
            case int number:
                writer.WriteElementString("integer", number.ToString(CultureInfo.InvariantCulture));
                break;
            case bool flag:
                writer.WriteRaw(flag ? "<true/>" : "<false/>");
                break;
            case SortedDictionary<string, object> dictionary:
                Container(writer, "dict", level, () =>
                {
                    foreach (var (key, item) in dictionary)
                    {
                        writer.WriteWhitespace(new string('\t', level + 1));
                        writer.WriteElementString("key", key);
                        writer.WriteWhitespace("\n");
                        Value(writer, item, level + 1);
                    }
                });
                return;
            case List<object> list:
                Container(writer, "array", level, () => list.ForEach(item => Value(writer, item, level + 1)));
                return;
            default:
                throw new NotSupportedException("A property list holds strings, integers, booleans, lists and dictionaries.");
        }

        writer.WriteWhitespace("\n");
    }

    private static void Container(XmlWriter writer, string name, int level, Action items)
    {
        writer.WriteStartElement(name);
        writer.WriteWhitespace("\n");
        items();
        writer.WriteWhitespace(new string('\t', level));
        writer.WriteFullEndElement();
        writer.WriteWhitespace("\n");
    }
}
