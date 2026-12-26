using System.Buffers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Workstation;

/// <summary>Changes values in a JSON text with comments and trailing commas, and copies everything around them.</summary>
/// <param name="source">The text without a byte order mark.</param>
internal sealed class CommentedJson(ReadOnlyMemory<byte> source)
{
    private readonly ArrayBufferWriter<byte> _output = new();
    private int _copied;

    /// <summary>Returns the text with other values. It can be called once.</summary>
    /// <param name="before">What the text holds.</param>
    /// <param name="after">
    /// What it should hold. An object that lacks a member of <paramref name="before"/> and an array that lacks an entry are replaced as a whole,
    /// with their comments. An array can also have become the member <c>list</c> of an object.
    /// </param>
    public byte[] Rewrite(JsonObject before, JsonObject after)
    {
        Utf8JsonReader reader = new(source.Span, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        reader.Read();
        Visit(ref reader, before, after);
        _output.Write(source.Span[_copied..]);
        return _output.WrittenSpan.ToArray();
    }

    private static string Text(JsonNode? node) => node?.ToJsonString() ?? "null";

    private static string Member(KeyValuePair<string, JsonNode?> member) => $"\"{JsonEncodedText.Encode(member.Key)}\": {Text(member.Value)}";

    private void Visit(ref Utf8JsonReader reader, JsonNode? before, JsonNode? after)
    {
        if (JsonNode.DeepEquals(before, after))
        {
            reader.Skip();
            return;
        }

        switch (before, after)
        {
            case (JsonObject was, JsonObject next) when was.All(member => next.ContainsKey(member.Key)):
                VisitObject(ref reader, was, next);
                break;
            case (JsonArray was, JsonArray next) when next.Count >= was.Count:
                VisitArray(ref reader, was, next);
                break;
            case (JsonArray was, JsonObject next) when next["list"] is JsonArray list:
                Insert((int)reader.TokenStartIndex, "{\"list\": ");
                Visit(ref reader, was, list);
                Insert((int)reader.BytesConsumed, string.Concat(next.Where(static member => member.Key != "list").Select(static member => $", {Member(member)}")) + "}");
                break;
            default:
                Insert((int)reader.TokenStartIndex, Text(after));
                reader.Skip();
                _copied = (int)reader.BytesConsumed;
                break;
        }
    }

    private void VisitObject(ref Utf8JsonReader reader, JsonObject before, JsonObject after)
    {
        int? last = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var name = reader.GetString()!;
            reader.Read();
            Visit(ref reader, before[name], after[name]);
            last = (int)reader.BytesConsumed;
        }

        Append(last, (int)reader.TokenStartIndex, after.Where(member => !before.ContainsKey(member.Key)).Select(Member));
    }

    private void VisitArray(ref Utf8JsonReader reader, JsonArray before, JsonArray after)
    {
        int? last = null;
        var index = 0;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            Visit(ref reader, before[index], after[index]);
            last = (int)reader.BytesConsumed;
            index++;
        }

        Append(last, (int)reader.TokenStartIndex, after.Skip(index).Select(Text));
    }

    /// <summary>Adds entries after the last one, so that a trailing comma and a comment behind it stay where they are.</summary>
    private void Append(int? last, int end, IEnumerable<string> additions)
    {
        var text = string.Join(", ", additions);
        if (text.Length != 0)
        {
            Insert(last ?? end, last is null ? text : $", {text}");
        }
    }

    private void Insert(int position, string text)
    {
        _output.Write(source.Span[_copied..position]);
        _output.Write(TemplateText.Utf8.GetBytes(text));
        _copied = position;
    }
}
