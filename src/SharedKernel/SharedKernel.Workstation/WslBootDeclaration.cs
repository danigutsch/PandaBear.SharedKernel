namespace SharedKernel.Workstation;

/// <summary>The scheduled task that starts a WSL distribution together with Windows, before anyone signs in.</summary>
/// <param name="task">The name of the task: ASCII letters, digits, <c>.</c>, <c>_</c>, and <c>-</c>.</param>
/// <exception cref="ArgumentNullException"><paramref name="task"/> is <see langword="null"/>.</exception>
public sealed class WslBootDeclaration(string task)
{
    /// <summary>Gets the name of the task.</summary>
    public string Task { get; } = task ?? throw new ArgumentNullException(nameof(task));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => DeclarationRules.IsName(Task, "._-") ? null : "task must have only letters, digits, ., _, and -, and not start with -.";
}
