using SharedKernel.InputNormalization;

namespace SharedKernel.Vault.Workflows;

/// <summary>
/// Password prompts of one command run. Each prompt observes cancellation and shows its text on one line, a prompt
/// that fails, for example without a terminal, is recognized as an input or output problem, and the run can tell
/// whether a prompt waits for the user.
/// </summary>
public sealed class PasswordPrompts
{
    private readonly VaultEnvironment environment;
    private readonly CancellationToken ct;
    private InvalidOperationException? failure;
    private bool asking;

    /// <summary>Wraps the prompts of an environment for one run.</summary>
    /// <param name="environment">Environment whose prompts ask the user.</param>
    /// <param name="ct">Cancels the run; checked before and after each prompt.</param>
    /// <exception cref="ArgumentNullException"><paramref name="environment"/> is <see langword="null"/>.</exception>
    public PasswordPrompts(VaultEnvironment environment, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(environment);
        this.environment = environment;
        this.ct = ct;
        Environment = environment with
        {
            ReadPassword = prompt => Ask(environment.ReadPassword, prompt),
            ReadNewPassword = prompt => Ask(environment.ReadNewPassword, prompt),
        };
    }

    /// <summary>The environment with every prompt going through this instance.</summary>
    public VaultEnvironment Environment { get; }

    /// <summary>Whether standard input is a terminal, so a password can be asked.</summary>
    public bool IsInteractive => environment.IsInteractive;

    /// <summary>
    /// Whether a prompt of this run waits for the user's answer. A canceled run writes nothing after such a prompt, so
    /// the command can end without waiting for it.
    /// </summary>
    public bool IsAsking => Volatile.Read(ref asking);

    /// <summary>Whether an exception is the failure of a prompt of this run.</summary>
    /// <param name="exception">Exception.</param>
    /// <returns><see langword="true"/> when a prompt of this run threw it.</returns>
    public bool Failed(Exception exception) => ReferenceEquals(exception, failure);

    private string Ask(Func<string, string> read, string prompt)
    {
        string answer;
        Volatile.Write(ref asking, true);
        try
        {
            // WHY: Checked once the prompt counts as waiting, so Ctrl+C either finds the run at a prompt or ends it here.
            ct.ThrowIfCancellationRequested();
            answer = read(PrintableText.OneLine(prompt));
        }
        catch (InvalidOperationException exception)
        {
            failure = exception;
            throw;
        }
        finally
        {
            Volatile.Write(ref asking, false);
        }

        // WHY: Ctrl+C during a prompt ends the run before the answer is used.
        ct.ThrowIfCancellationRequested();
        return answer;
    }
}
