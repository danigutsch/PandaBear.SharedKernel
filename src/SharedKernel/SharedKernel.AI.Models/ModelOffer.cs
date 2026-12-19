namespace SharedKernel.AI.Models;

/// <summary>A model that a provider offers.</summary>
/// <param name="Id">The name that requests use.</param>
public sealed record ModelOffer(string Id)
{
    /// <summary>Gets the most tokens that the model can read and write in one request, or <see langword="null"/> when it is unknown.</summary>
    public int? ContextLength { get; init; }

    /// <summary>Gets a value indicating whether the model can call tools.</summary>
    public bool CallsTools { get; init; }

    /// <summary>Gets a value indicating whether the model costs nothing.</summary>
    public bool IsFree { get; init; }

    /// <summary>Gets the best protection that the model can give to prompts and answers.</summary>
    public DataProtection Data { get; init; }

    /// <summary>Gets what <see cref="Data"/> rests on.</summary>
    public DataAssurance Assurance { get; init; }

    /// <summary>Gets the servers behind OpenRouter that keep nothing. Requests that need zero retention are limited to them.</summary>
    public IReadOnlyList<string> ServersWithoutRetention { get; init; } = [];

    /// <inheritdoc />
    public bool Equals(ModelOffer? other)
        => other is not null
            && Id == other.Id
            && ContextLength == other.ContextLength
            && CallsTools == other.CallsTools
            && IsFree == other.IsFree
            && Data == other.Data
            && Assurance == other.Assurance
            && ServersWithoutRetention.SequenceEqual(other.ServersWithoutRetention, StringComparer.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Id, ContextLength, CallsTools, IsFree, Data, Assurance, ServersWithoutRetention.Count);

    /// <summary>Finds the first reason why the model does not follow the rules.</summary>
    /// <param name="mode">The rules.</param>
    /// <returns>The reason, or <see langword="null"/> when the model follows them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mode"/> is <see langword="null"/>.</exception>
    public ModelProblem? ProblemWith(ModelMode mode)
    {
        ArgumentNullException.ThrowIfNull(mode);

        return mode.FreeOnly && !IsFree ? ModelProblem.NotFree
            : Data < mode.Data ? ModelProblem.DataNotProtected
            : null;
    }
}
