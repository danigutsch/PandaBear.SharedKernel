using System.Globalization;
using System.Text.Json.Serialization;

namespace SharedKernel.Backups.Restic;

/// <summary>The <c>windowsTask</c> section: a daily elevated backup of a directory with a snapshot of the volume.</summary>
/// <param name="Name">The name of the task in the root folder of Task Scheduler.</param>
/// <param name="Source">The text in the source field of the task, which marks a task that this declaration may change.</param>
/// <param name="Directory">The directory for the worker, restic, and the settings of the job, on a fixed local drive, to which only administrators can write.</param>
/// <param name="ResticSha256">The SHA-256 of the approved restic.</param>
/// <param name="Repository">The HTTPS address of the repository.</param>
/// <param name="Account">The account on the REST server.</param>
/// <param name="CredentialFile">The file with the restic variables, which only the account of the task may read. It can start with <c>~</c> as <paramref name="Root"/> can.</param>
/// <param name="Root">
/// The directory to back up, on a fixed local drive. <c>~</c>, or <c>~/</c> or <c>~\</c> at the start, stands for the profile folder of the account that runs the
/// command. <see cref="BackupsConfiguration.ResolveWindowsTask"/> replaces it.
/// </param>
/// <param name="Excludes">The patterns of what restic leaves out, without regard to case. The credential file is always left out.</param>
/// <param name="StartTime">The local time of the backup, as <c>HH:mm</c>.</param>
/// <param name="RandomDelayMinutes">The largest random delay in minutes.</param>
/// <param name="Vault">The vault with the passwords of the credential file, or <see langword="null"/> when another program writes that file.</param>
public sealed record WindowsTaskDeclaration(
    string Name,
    string Source,
    string Directory,
    string ResticSha256,
    string Repository,
    string Account,
    string CredentialFile,
    string Root,
    IReadOnlyList<string>? Excludes = null,
    string StartTime = "12:00",
    int RandomDelayMinutes = 60,
    WindowsVaultDeclaration? Vault = null)
{
    /// <summary>Gets the SHA-256 of the approved worker, or <see langword="null"/> for the worker that comes with the tool.</summary>
    public string? WorkerSha256 { get; init; }

    /// <summary>Gets whether restic leaves out files that are only online, such as those of OneDrive Files On-Demand.</summary>
    public bool ExcludeCloudFiles { get; init; }

    /// <summary>Gets how many logs of restic are kept, or <see langword="null"/> for 14.</summary>
    public int? KeptLogs { get; init; }

    /// <summary>Gets the parsed start time.</summary>
    [JsonIgnore]
    internal TimeOnly Start => TimeOnly.ParseExact(StartTime, "HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Gets the first problem of the section, or <see langword="null"/>.</summary>
    internal string? Problem => TaskProblem() ?? JobProblem();

    /// <summary>Refuses a declaration whose <c>~</c> was not replaced, because the job runs without a guarantee about its environment.</summary>
    /// <exception cref="InvalidOperationException">A path starts with <c>~</c>.</exception>
    internal void RequireAbsolutePaths()
    {
        if (WindowsPath.IsHome(CredentialFile) || WindowsPath.IsHome(Root))
        {
            throw new InvalidOperationException(
                $"The credential file and the root of the backup must be absolute paths. {nameof(BackupsConfiguration)}.{nameof(BackupsConfiguration.ResolveWindowsTask)} replaces ~.");
        }
    }

    /// <summary>Reports whether an address names a repository below an account.</summary>
    internal static bool IsRepository(string? address) =>
        BackupRules.Endpoint(address) is { } endpoint && endpoint.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Length > 1;

    /// <summary>Reports whether a text is a time of day. The parser also takes 24:00, which is another day.</summary>
    private static bool IsTime(string text) =>
        TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
        && time.ToString("HH:mm", CultureInfo.InvariantCulture) == text;

    private string? TaskProblem() => this switch
    {
        _ when !BackupRules.IsText(Name, 200) || !WindowsPath.IsName(Name) || Name.Contains('\\', StringComparison.Ordinal) => "name must be the name of a task without a folder.",
        _ when !BackupRules.IsText(Source, 200) => "source must be one line of text.",
        _ when !WindowsPath.IsAbsolute(Directory) => "directory must be an absolute Windows path.",
        _ when WorkerSha256 is not null && !BackupRules.IsSha256(WorkerSha256) => "workerSha256 must be 64 hexadecimal digits.",
        _ when !BackupRules.IsSha256(ResticSha256) => "resticSha256 must be 64 hexadecimal digits.",
        _ when !IsTime(StartTime) => "startTime must be a time such as 12:00.",
        { RandomDelayMinutes: < 0 or > 1440 } => "randomDelayMinutes must be from 0 to 1440.",
        _ => null,
    };

    private string? JobProblem() => this switch
    {
        _ when !IsRepository(Repository) => "repository must be an HTTPS address with an account and a repository, without user information.",
        _ when !BackupRules.IsSegment(Account) => "account must have 1 to 128 letters, digits, or -_. characters.",
        _ when !WindowsPath.IsAbsoluteOrHome(CredentialFile) => "credentialFile must be an absolute Windows path or start with ~.",
        _ when !WindowsPath.IsAbsoluteOrHome(Root) => "root must be an absolute Windows path or start with ~.",
        _ when Excludes?.Any(static exclude => !BackupRules.IsText(exclude, 1024)) == true => "excludes must hold patterns of one line.",
        { KeptLogs: < 1 or > 1000 } => "keptLogs must be from 1 to 1000.",
        { Vault.Problem: { } vault } => "vault." + vault,
        _ => null,
    };
}
