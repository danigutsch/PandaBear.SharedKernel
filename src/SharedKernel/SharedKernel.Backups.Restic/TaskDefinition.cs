using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace SharedKernel.Backups.Restic;

/// <summary>The declared task: a daily run of the worker with the highest rights of the account and without its password.</summary>
/// <param name="Declaration">The declaration.</param>
/// <param name="Sid">The security identifier of the account.</param>
/// <param name="UserName">The name of the account with its domain.</param>
/// <param name="Worker">The installed worker.</param>
/// <param name="Job">The installed settings of the job.</param>
internal sealed record TaskDefinition(WindowsTaskDeclaration Declaration, string Sid, string UserName, ApprovedFile Worker, ApprovedFile Job)
{
    /// <summary>The start of the names of the installed workers.</summary>
    public const string WorkerName = "backup-worker";

    private const int MaxCharacters = 262144;

    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private static readonly TimeSpan StandardLimit = TimeSpan.FromHours(72);

    private static readonly string[] TriggerElements = ["StartBoundary", "Enabled", "ExecutionTimeLimit", "ScheduleByDay", "RandomDelay"];

    /// <summary>The flags of a current task, with the values that Task Scheduler uses for an absent element.</summary>
    private static readonly (string Name, bool Default, bool Wanted)[] SettingFlags =
    [
        ("StartWhenAvailable", false, true),
        ("Enabled", true, true),
        ("DisallowStartOnRemoteAppSession", false, false),
        ("Volatile", false, false),
        ("RunOnlyIfIdle", false, false),
        ("RunOnlyIfNetworkAvailable", false, false),
        ("DisallowStartIfOnBatteries", true, true),
        ("StopIfGoingOnBatteries", true, true),
    ];

    private string Arguments => $"run --settings \"{Job.Path}\" --sha256 {Job.Sha256}";

    private TimeSpan RandomDelay => TimeSpan.FromMinutes(Declaration.RandomDelayMinutes);

    /// <summary>Returns the definition for Task Scheduler.</summary>
    /// <param name="firstDay">The day of the first run.</param>
    public string Render(DateOnly firstDay)
    {
        var start = firstDay.ToDateTime(Declaration.Start).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        return Element(
            "Task",
            new XAttribute("version", "1.3"),
            Element("RegistrationInfo", Element("Source", Declaration.Source), Element("URI", '\\' + Declaration.Name)),
            Element(
                "Triggers",
                Element(
                    "CalendarTrigger",
                    Element("Enabled", true),
                    Element("StartBoundary", start),
                    RandomDelay == TimeSpan.Zero ? null : Element("RandomDelay", XmlConvert.ToString(RandomDelay)),
                    Element("ScheduleByDay", Element("DaysInterval", 1)))),
            Element(
                "Principals",
                Element("Principal", new XAttribute("id", "Owner"), Element("UserId", Sid), Element("LogonType", "S4U"), Element("RunLevel", "HighestAvailable"))),
            Element(
                "Settings",
                Element("MultipleInstancesPolicy", "IgnoreNew"),
                Element("DisallowStartIfOnBatteries", true),
                Element("StopIfGoingOnBatteries", true),
                Element("StartWhenAvailable", true),
                Element("Enabled", true)),
            Element(
                "Actions",
                new XAttribute("Context", "Owner"),
                Element("Exec", Element("Command", Worker.Path), Element("Arguments", Arguments), Element("WorkingDirectory", WindowsPath.Directory(Worker.Path)))))
            .ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Compares a registered task with the declaration.</summary>
    /// <param name="task">The registered task, or <see langword="null"/>.</param>
    /// <param name="today">The local day. A task that starts later than tomorrow is not current.</param>
    /// <exception cref="InvalidOperationException">The definition of the task is not understood. The message holds nothing of it.</exception>
    public TaskState Inspect(RegisteredTask? task, DateOnly today)
    {
        if (task is null)
        {
            return TaskState.Missing;
        }

        try
        {
            using StringReader text = new(task.Xml);
            using var reader = XmlReader.Create(
                text, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = MaxCharacters, XmlResolver = null });
            var root = XElement.Load(reader);
            return task.HasKnownOwner && IsManaged(root)
                ? task.IsProtected && IsCurrent(root, today) ? TaskState.Current : TaskState.Managed
                : TaskState.Unknown;
        }
        catch (Exception exception) when (exception is XmlException or FormatException or InvalidOperationException or OverflowException)
        {
            // WHY: A definition can hold the arguments of an unrelated program, so the cause is not kept.
            throw new InvalidOperationException("The definition of the registered task is not understood.");
        }
    }

    /// <summary>Reports whether the one action of a task is a worker of this backup, for the same account and with the declared mark.</summary>
    private bool IsManaged(XElement task)
    {
        var actions = task.Element(Ns + "Actions");
        var action = actions?.Elements().SingleOrDefault();
        var principal = task.Element(Ns + "Principals")?.Elements().SingleOrDefault();
        return task.Name == Ns + "Task"
            && action?.Name == Ns + "Exec"
            && principal?.Name == Ns + "Principal"
            && principal.Element(Ns + "GroupId") is null
            && (IsSame(Text(principal, "UserId"), Sid) || IsSame(Text(principal, "UserId"), UserName))
            && ((string?)actions!.Attribute("Context") is not { Length: > 0 } context || context == (string?)principal.Attribute("id"))
            && Text(task.Element(Ns + "RegistrationInfo"), "Source") == Declaration.Source
            && IsWorker(Text(action, "Command"));
    }

    /// <summary>Reports whether a program is a worker of any version in the declared directory.</summary>
    private bool IsWorker(string? command)
    {
        var prefix = WindowsPath.Join(Declaration.Directory, WorkerName + ".");
        const string extension = ".exe";
        return command is not null
            && command.Length == prefix.Length + Worker.Sha256.Length + extension.Length
            && command.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && command.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
            && BackupRules.IsSha256(command[prefix.Length..^extension.Length]);
    }

    private bool IsCurrent(XElement task, DateOnly today)
    {
        var action = task.Element(Ns + "Actions")!.Elements().Single();
        return IsSame(Text(action, "Command"), Worker.Path)
            && Text(action, "Arguments") == Arguments
            && IsSame(Text(action, "WorkingDirectory"), WindowsPath.Directory(Worker.Path))
            && HasCurrentPrincipal(task.Element(Ns + "Principals")!.Elements().Single())
            && HasCurrentSettings(task.Element(Ns + "Settings"))
            && HasCurrentTrigger(task.Element(Ns + "Triggers")?.Elements().SingleOrDefault(), today);
    }

    private static bool HasCurrentPrincipal(XElement principal) =>
        Text(principal, "LogonType") == "S4U"
        && Text(principal, "RunLevel") == "HighestAvailable"
        && principal.Element(Ns + "RequiredPrivileges") is null
        && principal.Element(Ns + "ProcessTokenSidType") is null;

    private static bool HasCurrentSettings(XElement? settings) =>
        SettingFlags.All(flag => Flag(settings, flag.Name, flag.Default) == flag.Wanted)
        && HasStandardLimit(settings)
        && (Text(settings, "MultipleInstancesPolicy") ?? "IgnoreNew") == "IgnoreNew"
        && settings?.Element(Ns + "DeleteExpiredTaskAfter") is null
        && settings?.Element(Ns + "RestartOnFailure") is null;

    private bool HasCurrentTrigger(XElement? trigger, DateOnly today) =>
        trigger?.Name == Ns + "CalendarTrigger"
        && trigger.Elements().All(static element => element.Name.Namespace == Ns && TriggerElements.Contains(element.Name.LocalName, StringComparer.Ordinal))
        && Flag(trigger, "Enabled", true)
        && HasStandardLimit(trigger)
        && trigger.Element(Ns + "ScheduleByDay")?.Elements().SingleOrDefault() is { Value: "1" } interval
        && interval.Name == Ns + "DaysInterval"
        && Duration(Text(trigger, "RandomDelay"), TimeSpan.Zero) == RandomDelay
        && HasCurrentStart(Text(trigger, "StartBoundary"), today);

    /// <summary>Reports whether a start has the declared local time. One with a zone would move with daylight saving time.</summary>
    private bool HasCurrentStart(string? text, DateOnly today) =>
        DateTime.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
        && TimeOnly.FromDateTime(start) == Declaration.Start
        && DateOnly.FromDateTime(start) <= today.AddDays(1);

    private static bool HasStandardLimit(XElement? element) => Duration(Text(element, "ExecutionTimeLimit"), StandardLimit) == StandardLimit;

    private static TimeSpan Duration(string? text, TimeSpan absent) => text is null ? absent : XmlConvert.ToTimeSpan(text);

    private static bool Flag(XElement? parent, string name, bool absent) => Text(parent, name) is { } text ? XmlConvert.ToBoolean(text) : absent;

    private static string? Text(XElement? parent, string name) => (string?)parent?.Element(Ns + name);

    private static bool IsSame(string? first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    private static XElement Element(string name, params object?[] content) => new(Ns + name, content);
}
