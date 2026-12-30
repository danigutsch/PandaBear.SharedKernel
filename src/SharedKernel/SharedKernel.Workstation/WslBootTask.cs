using System.Xml;
using System.Xml.Linq;

namespace SharedKernel.Workstation;

/// <summary>
/// The definition of the task. A WSL distribution belongs to one account, so the task runs as that account, with S4U, which stores no password.
/// </summary>
/// <param name="Name">The name of the task.</param>
/// <param name="Sid">The security identifier of the account.</param>
/// <param name="UserName">The name of the account with its domain.</param>
/// <param name="Distribution">The registered name of the distribution, which needs no quoting.</param>
internal sealed record WslBootTask(string Name, string Sid, string UserName, string Distribution)
{
    private const int MaxCharacters = 262144;
    private const string CommandPath = "Actions/Exec/Command";

    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private static readonly string[] Durations = ["Delay", "Duration", "ExecutionTimeLimit", "Interval", "WaitTimeout"];

    /// <summary>The values that Task Scheduler uses for an absent element, by the path of the element below the task.</summary>
    private static readonly Dictionary<string, string> Absent = new(StringComparer.Ordinal)
    {
        ["Triggers/BootTrigger/Enabled"] = "true",
        ["Triggers/BootTrigger/Repetition/StopAtDurationEnd"] = "false",
        ["Principals/Principal/RunLevel"] = "LeastPrivilege",
        ["Settings/AllowHardTerminate"] = "true",
        ["Settings/AllowStartOnDemand"] = "true",
        ["Settings/DisallowStartIfOnBatteries"] = "true",
        ["Settings/DisallowStartOnRemoteAppSession"] = "false",
        ["Settings/Enabled"] = "true",
        ["Settings/ExecutionTimeLimit"] = "PT72H",
        ["Settings/Hidden"] = "false",
        ["Settings/IdleSettings/Duration"] = "PT10M",
        ["Settings/IdleSettings/RestartOnIdle"] = "false",
        ["Settings/IdleSettings/StopOnIdleEnd"] = "true",
        ["Settings/IdleSettings/WaitTimeout"] = "PT1H",
        ["Settings/MultipleInstancesPolicy"] = "IgnoreNew",
        ["Settings/Priority"] = "7",
        ["Settings/RunOnlyIfIdle"] = "false",
        ["Settings/RunOnlyIfNetworkAvailable"] = "false",
        ["Settings/StartWhenAvailable"] = "false",
        ["Settings/StopIfGoingOnBatteries"] = "true",
        ["Settings/UseUnifiedSchedulingEngine"] = "false",
        ["Settings/Volatile"] = "false",
        ["Settings/WakeToRun"] = "false",
    };

    private static string Program => Path.Join(Environment.SystemDirectory, "wsl.exe");

    /// <summary>Returns the definition for Task Scheduler.</summary>
    public string Render() => Element(
        "Task",
        new XAttribute("version", "1.3"),
        Element("RegistrationInfo", Element("URI", '\\' + Name)),
        Element(
            "Triggers",
            Element(
                "BootTrigger",
                Element("Enabled", true),
                // WHY: WSL can still refuse to start seconds after Windows did, and whether an exit code counts for RestartOnFailure is not documented.
                // A distribution that runs already is left as it is.
                Element("Repetition", Element("Interval", "PT1M"), Element("Duration", "PT5M")))),
        Element(
            "Principals",
            Element("Principal", new XAttribute("id", "Owner"), Element("UserId", Sid), Element("LogonType", "S4U"), Element("RunLevel", "LeastPrivilege"))),
        Element(
            "Settings",
            Element("MultipleInstancesPolicy", "IgnoreNew"),
            Element("DisallowStartIfOnBatteries", false),
            Element("StopIfGoingOnBatteries", false),
            Element("StartWhenAvailable", true),
            Element("Enabled", true),
            Element("ExecutionTimeLimit", "PT0S"),
            Element("UseUnifiedSchedulingEngine", true)),
        Element(
            "Actions",
            new XAttribute("Context", "Owner"),
            Element("Exec", Element("Command", Program), Element("Arguments", $"-d {Distribution} --exec /bin/true"))))
        .ToString(SaveOptions.DisableFormatting);

    /// <summary>
    /// Returns every value of the triggers, principals, settings, and actions of a definition that is not the declared one. The registration
    /// information names who registered a task and when, and does not change what the task does.
    /// </summary>
    /// <param name="current">The definition that Task Scheduler has.</param>
    /// <exception cref="InvalidOperationException">The definition is not understood, or the task starts no distribution.</exception>
    public IReadOnlyList<string> Differences(string current)
    {
        try
        {
            var actual = Values(current);
            if (!actual.Any(static value => value.Key.StartsWith(CommandPath, StringComparison.Ordinal) && IsSame(value.Value, Program)))
            {
                throw new InvalidOperationException($"The scheduled task {Name} starts another program. Review that task first, or declare another name.");
            }

            var wanted = Values(Render());
            return
            [
                .. actual.Keys.Union(wanted.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)
                    .Where(path => path == CommandPath
                        ? !IsSame(actual.GetValueOrDefault(path), wanted[path])
                        : actual.GetValueOrDefault(path) != wanted.GetValueOrDefault(path))
                    .Select(path => $"{path} {wanted.GetValueOrDefault(path, "(none)")} instead of {actual.GetValueOrDefault(path, "(none)")}"),
            ];
        }
        catch (Exception exception) when (exception is XmlException or FormatException or OverflowException)
        {
            // WHY: A definition can hold the arguments of an unrelated program, so the cause is not kept.
            throw new InvalidOperationException($"The definition of the scheduled task {Name} is not understood.");
        }
    }

    private static bool IsSame(string? first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    private Dictionary<string, string> Values(string xml)
    {
        using StringReader text = new(xml);
        using var reader = XmlReader.Create(
            text, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = MaxCharacters, XmlResolver = null });
        var task = XElement.Load(reader);
        if (task.Name != Ns + "Task")
        {
            throw new FormatException("The root is no task.");
        }

        Dictionary<string, string> values = new(Absent, StringComparer.Ordinal);
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (var section in task.Elements().Where(static element => element.Name != Ns + "RegistrationInfo"))
        {
            Walk(section, section.Name.LocalName);
        }

        // WHY: An action names its principal. A name that leads elsewhere is a difference.
        var context = (string?)task.Element(Ns + "Actions")?.Attribute("Context");
        if (context is { Length: > 0 } && context != (string?)task.Element(Ns + "Principals")?.Element(Ns + "Principal")?.Attribute("id"))
        {
            values["Actions/@Context"] = context;
        }

        return values;

        void Walk(XElement element, string path)
        {
            // WHY: A trigger, principal, or action counts by itself, so a default of its values cannot stand in for a missing one.
            var isEntry = element.Parent?.Name.LocalName is "Triggers" or "Principals" or "Actions";
            if (isEntry)
            {
                Add(path, "present");
            }

            foreach (var child in element.Elements())
            {
                Walk(child, $"{path}/{child.Name.LocalName}");
            }

            if (!element.HasElements && !isEntry)
            {
                Add(path, Normalize(path, element.Value));
            }
        }

        // WHY: A second trigger or action repeats a path, and must not hide behind the first.
        void Add(string path, string value)
        {
            var key = path;
            for (var index = 2; !seen.Add(key); index++)
            {
                key = $"{path}#{index}";
            }

            values[key] = value;
        }
    }

    private string Normalize(string path, string value) => path switch
    {
        // WHY: Task Scheduler reports the account as its identifier or as its name.
        "Principals/Principal/UserId" when IsSame(value, UserName) => Sid,
        "Actions/Exec/Arguments" or "Settings/Priority" => value,
        _ when value is "true" or "1" => "true",
        _ when value is "false" or "0" => "false",
        _ when Durations.Any(name => path.EndsWith('/' + name, StringComparison.Ordinal)) => XmlConvert.ToString(XmlConvert.ToTimeSpan(value)),
        _ => value,
    };

    private static XElement Element(string name, params object[] content) => new(Ns + name, content);
}
