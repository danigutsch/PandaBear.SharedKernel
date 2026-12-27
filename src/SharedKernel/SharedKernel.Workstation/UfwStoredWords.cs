namespace SharedKernel.Workstation;

/// <summary>Reads the words after the action of a rule that <c>ufw show added</c> prints.</summary>
/// <param name="text">The whole row.</param>
/// <param name="action">The action.</param>
/// <param name="words">The words after the action.</param>
internal sealed class UfwStoredWords(string text, string action, string[] words)
{
    private readonly List<string> _name = [];
    private string? _ports;
    private string? _protocol;
    private string? _interface;
    private string _source = UfwRow.Anywhere;
    private bool _isAfterSource;
    private bool _isLimited;
    private bool _isIncoming = true;

    /// <summary>Returns the rule.</summary>
    public UfwRow Read()
    {
        for (var rest = words; rest is not ([] or ["comment", ..]);)
        {
            rest = rest is [var key, var value, ..] && HasValue(key, value) ? rest[2..] : Single(rest);
        }

        var target = _ports ?? (_name.Count > 0 ? string.Join(' ', _name).Trim('\'') : UfwRow.Anywhere);
        return new UfwRow(text, action, _protocol is null ? target : $"{target}/{_protocol}", _source, _isLimited, IsIpv6: false, _isIncoming)
        {
            Interface = _interface,
        };
    }

    /// <summary>Reads a word that a value follows, and reports whether it was one.</summary>
    private bool HasValue(string key, string value)
    {
        switch (key)
        {
            case "on":
                _isLimited = true;
                _interface = value;
                return true;
            case "from":
                _isAfterSource = true;
                _source = value == "any" ? UfwRow.Anywhere : value;
                return true;
            case "to":
                _isAfterSource = false;
                _isLimited |= value != "any";
                return true;
            case "port" when _isAfterSource:
                _isLimited = true;
                return true;
            case "port":
                _ports = value;
                return true;
            case "proto":
                _protocol = value;
                return true;
            default:
                return false;
        }
    }

    private string[] Single(string[] rest)
    {
        switch (rest[0])
        {
            case "out":
                _isIncoming = false;
                break;
            case "in" or "log" or "log-all" or "app":
                break;
            default:
                _name.Add(rest[0]);
                break;
        }

        return rest[1..];
    }
}
