using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>A declared task with approved files in a throwaway directory, and a Task Scheduler and a protected directory in memory.</summary>
internal sealed class WindowsTaskScenario : IDisposable
{
    /// <summary>The account of the task.</summary>
    public const string Sid = "S-1-5-21-111-222-333-1001";
    /// <summary>The name of the account.</summary>
    public const string UserName = @"EXAMPLE\person";
    /// <summary>The time of the plan, before the start time of the task.</summary>
    public static readonly DateTime Morning = new(2026, 11, 20, 8, 0, 0, DateTimeKind.Local);
    /// <summary>The day of <see cref="Morning"/>.</summary>
    public static readonly DateOnly Day = DateOnly.FromDateTime(Morning);

    private static readonly byte[] Restic = Encoding.UTF8.GetBytes("restic program");
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Creates the scenario with nothing installed.</summary>
    public WindowsTaskScenario()
    {
        WorkerPath = Path.Join(_directory.Path, "worker.exe");
        ResticPath = Path.Join(_directory.Path, "restic.exe");
        File.WriteAllBytes(ResticPath, Restic);
        UseWorker(Image(WorkerImage.Identity));
    }

    /// <summary>Gets the declaration.</summary>
    public WindowsTaskDeclaration Declaration { get; private set; } = Declare();

    /// <summary>Gets or sets the approved worker to install.</summary>
    public string? WorkerPath { get; set; }

    /// <summary>Gets the approved restic to install.</summary>
    public string ResticPath { get; }

    /// <summary>Gets Task Scheduler.</summary>
    public FakeTaskStore Store { get; } = new();

    /// <summary>Gets the protected directory.</summary>
    public FakeWindowsFiles Files { get; } = new();

    /// <summary>Gets the definition of the task.</summary>
    public TaskDefinition Definition => new(
        Declaration, Sid, UserName, ApprovedFile.In(Declaration.Directory, TaskDefinition.WorkerName, Declaration.WorkerSha256!, ".exe"), new ApprovedFile(@"C:\Tools\Backup\job.json", new string('B', 64)));

    /// <summary>Returns a valid declaration.</summary>
    public static WindowsTaskDeclaration Declare() => new(
        "Example backup",
        "Example.Backup",
        @"C:\Tools\Backup",
        Convert.ToHexString(SHA256.HashData(Restic)),
        "https://backup.example.invalid/laptop/files",
        "laptop",
        @"C:\Users\example\restic.env",
        @"C:\Users\example",
        ["*.vhdx", ".ssh"])
    {
        WorkerSha256 = new string('a', 64),
    };

    /// <summary>Returns the smallest image that the checks of the worker read.</summary>
    public static byte[] Image(ReadOnlySpan<byte> content, ushort machine = 0x8664, ushort characteristics = 0x0022)
    {
        const int peHeader = 0x40;
        const int optionalHeader = peHeader + 24;
        var image = new byte[512 + content.Length];
        "MZ"u8.CopyTo(image);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(0x3c), peHeader);
        "PE\0\0"u8.CopyTo(image.AsSpan(peHeader));
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(peHeader + 4), machine);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(peHeader + 20), 240);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(peHeader + 22), characteristics);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(optionalHeader), 0x20b);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(optionalHeader + 108), 16);
        content.CopyTo(image.AsSpan(512));
        return image;
    }

    /// <summary>Writes a worker and approves its digest.</summary>
    public void UseWorker(byte[] content)
    {
        File.WriteAllBytes(WorkerPath!, content);
        Declaration = Declaration with { WorkerSha256 = Convert.ToHexString(SHA256.HashData(content)) };
    }

    /// <summary>Changes the declaration.</summary>
    public void Declare(Func<WindowsTaskDeclaration, WindowsTaskDeclaration> change) => Declaration = change(Declaration);

    /// <summary>Runs the plan.</summary>
    public async Task<IReadOnlyList<BackupFinding>> Run(bool apply, bool isElevated = true, DateTime? time = null) =>
        await WindowsBackupTask.Plan(Declaration, WorkerPath, ResticPath, Sid, UserName, Store, Files)
            .Run(time ?? Morning, apply, isElevated, TestContext.Current.CancellationToken);

    /// <summary>Runs the plan and returns the verdict of its one finding.</summary>
    public async Task<BackupVerdict> Apply(bool isElevated = true)
    {
        var findings = await Run(apply: true, isElevated);
        return findings.ShouldHaveSingleItem().Verdict;
    }

    /// <summary>Changes the text of the registered definition.</summary>
    public void Edit(string before, string after)
    {
        Store.Task!.Xml.ShouldContain(before, StringComparison.Ordinal);
        Store.Task = Store.Task with { Xml = Store.Task.Xml.Replace(before, after, StringComparison.Ordinal) };
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
