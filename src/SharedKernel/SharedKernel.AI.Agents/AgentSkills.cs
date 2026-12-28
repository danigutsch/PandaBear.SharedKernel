using Microsoft.Agents.AI;
using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents;

/// <summary>The skills that an agent can load when it needs them, in the Agent Skills format: one directory with a <c>SKILL.md</c> for each.</summary>
public sealed record AgentSkills
{
    /// <summary>Creates the skills of several places. When two places have a skill of one name, the earlier place wins.</summary>
    /// <param name="sources">The places, the most trusted first.</param>
    /// <param name="sandbox">Where the scripts of skills run.</param>
    /// <param name="command">The image, workspace and limits for scripts. Its arguments and assets are replaced.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Two places have one name.</exception>
    public AgentSkills(IReadOnlyList<AgentSkillSource> sources, ICommandSandbox sandbox, SandboxCommand command)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(sandbox);
        ArgumentNullException.ThrowIfNull(command);
        var twice = sources.GroupBy(static source => source.Name, StringComparer.Ordinal).FirstOrDefault(static group => group.Count() > 1);
        if (twice is not null)
        {
            throw new ArgumentException($"Two places of skills are named \"{twice.Key}\".", nameof(sources));
        }

        Sources = sources;
        Sandbox = sandbox;
        Command = command;
    }

    /// <summary>Creates the skills of one directory.</summary>
    /// <param name="directory">The directory with the skills. Use a checkout that the agent cannot change, or it could rewrite its own rules.</param>
    /// <param name="sandbox">Where the scripts of skills run.</param>
    /// <param name="command">The image, workspace and limits for scripts. Its arguments and assets are replaced.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public AgentSkills(string directory, ICommandSandbox sandbox, SandboxCommand command)
        : this([new AgentSkillSource(DefaultSource, directory ?? throw new ArgumentNullException(nameof(directory)))], sandbox, command)
    {
    }

    /// <summary>The name of the place when there is only one directory.</summary>
    public const string DefaultSource = "skills";

    /// <summary>Gets the places, the most trusted first.</summary>
    public IReadOnlyList<AgentSkillSource> Sources { get; }

    /// <summary>Gets where the scripts of skills run.</summary>
    public ICommandSandbox Sandbox { get; }

    /// <summary>Gets the image, workspace and limits for scripts.</summary>
    public SandboxCommand Command { get; init; }

    /// <summary>Gets what chooses the skills that the agent is offered, or <see langword="null"/> for all. It runs after names are settled, so leaving a skill out never brings back one that it shadows.</summary>
    public Func<AgentSkillInfo, bool>? Filter { get; init; }

    /// <summary>Lists every skill of the places in the order of places and names, with the ones that lost their name to an earlier place.</summary>
    /// <param name="sources">The places, the most trusted first.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The skills.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sources"/> is <see langword="null"/>.</exception>
    public static async Task<IReadOnlyList<AgentSkillInfo>> List(IReadOnlyList<AgentSkillSource> sources, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sources);
        using var source = new OrderedSkillSource(sources, runner: null);
        var entries = await source.Read(new AgentSkillsSourceContext(new ListingAgent(), null), ct).ConfigureAwait(false);
        return [.. entries.Select(static entry => entry.Info)];
    }
}
