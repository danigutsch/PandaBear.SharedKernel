using System.Text;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>A vault in memory that answers as rbw does, on Linux or through <c>wsl.exe</c> in a distribution.</summary>
internal sealed class FakeVault : IToolRunner
{
    /// <summary>The path of the program below the home directory.</summary>
    public const string Program = "/home/example/.cargo/bin/rbw";

    /// <summary>The system directory of Windows.</summary>
    public static readonly string SystemDirectory = OperatingSystem.IsWindows() ? Environment.SystemDirectory : "/windows/system32";

    /// <summary>Gets the names of the items with their notes.</summary>
    public List<(string Name, string Note)> Items { get; } = [];

    /// <summary>Gets or sets whether the vault is locked.</summary>
    public bool IsLocked { get; set; }

    /// <summary>Gets or sets whether the program runs longer than its time limit.</summary>
    public bool IsLate { get; set; }

    /// <summary>Gets or sets after how many reads of an item the vault locks itself.</summary>
    public int ReadsUntilLocked { get; set; } = int.MaxValue;

    /// <summary>Gets the answers that take the place of the usual ones, by the command inside the distribution or of the program.</summary>
    public Dictionary<string, (int ExitCode, string Text)> Answers { get; } = [];

    /// <summary>Gets the programs that ran.</summary>
    public List<ToolRequest> Runs { get; } = [];

    /// <summary>Gets the commands of the vault program that ran.</summary>
    public List<string> Commands { get; } = [];

    /// <summary>Gets the output with every item that was returned.</summary>
    public List<SecretBytes> Returned { get; } = [];

    /// <summary>Returns the id of the item at a position.</summary>
    public static string Id(int index) => new Guid(index + 1, 0, 0, new byte[8]).ToString();

    /// <summary>Creates a client of this vault for the system that runs the test.</summary>
    public VaultClient Client() => Client(OperatingSystem.IsWindows());

    /// <summary>Creates a client of this vault.</summary>
    public VaultClient Client(bool isWindows) =>
        new(new VaultConfiguration(1, "~/.cargo/bin/rbw", isWindows ? "Example" : null), "/home/example", isWindows ? SystemDirectory : null, this);

    /// <summary>Runs a program.</summary>
    public Task<ToolResult> Run(ToolRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Runs.Add(request);
        if (IsLate)
        {
            throw new TimeoutException("late");
        }

        string[] arguments = [.. request.Arguments];
        if (Path.GetFileName(request.Executable) == "wsl.exe")
        {
            arguments = arguments[3..];
            var command = string.Join(' ', arguments);
            if (Answers.TryGetValue(command, out var query))
            {
                return Task.FromResult(Answer(query.ExitCode, query.Text));
            }

            if (arguments[0] != "/usr/bin/env")
            {
                return Task.FromResult(command == "/usr/bin/id -u" ? Answer(0, "1000\n") : Answer(0, "/home/example\n"));
            }

            arguments = arguments[(Array.IndexOf(arguments, Program) + 1)..];
        }

        var asked = string.Join(' ', arguments);
        Commands.Add(asked);
        return Task.FromResult(Answers.TryGetValue(asked, out var answer) ? Answer(answer.ExitCode, answer.Text) : Vault(arguments));
    }

    /// <inheritdoc />
    public Task<int> RunAttached(ToolRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException("The vault program never gets the terminal.");

    private static ToolResult Answer(int exitCode, string text) => new(exitCode, SecretBytes.CopyOf(Encoding.UTF8.GetBytes(text)));

    private ToolResult Vault(string[] arguments)
    {
        if (arguments is ["unlocked"])
        {
            return Answer(IsLocked ? 1 : 0, string.Empty);
        }

        if (IsLocked)
        {
            throw new InvalidOperationException("The locked vault would ask for the master password.");
        }

        if (arguments is ["list", "--fields", "id,name"])
        {
            return Answer(0, string.Concat(Items.Select(static (item, index) => $"{Id(index)}\t{item.Name}\n")));
        }

        var (_, note) = Items[Enumerable.Range(0, Items.Count).Single(index => Id(index) == arguments[^1])];
        IsLocked |= --ReadsUntilLocked == 0;
        var output = Answer(0, arguments[1] == "--raw" ? $$"""{ "data": { "password": "{{note}}" } }""" : note + "\n");
        Returned.Add(output.StandardOutput);
        return output;
    }
}
