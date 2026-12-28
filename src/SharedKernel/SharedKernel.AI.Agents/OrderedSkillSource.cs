using Microsoft.Agents.AI;

namespace SharedKernel.AI.Agents;

/// <summary>Reads the skills of several places, where the earlier place wins a name.</summary>
internal sealed class OrderedSkillSource : AgentSkillsSource
{
    private readonly List<(AgentSkillSource Source, AgentFileSkillsSource Files)> _places = [];
    private readonly Dictionary<string, AgentSkillInfo> _offered = new(StringComparer.Ordinal);

    /// <summary>Creates the source.</summary>
    public OrderedSkillSource(IReadOnlyList<AgentSkillSource> sources, Func<AgentSkillSource, AgentFileSkillScriptRunner>? runner)
    {
        foreach (var source in sources.Where(static source => Directory.Exists(source.Directory)))
        {
            _places.Add((source, new AgentFileSkillsSource(source.Directory, runner?.Invoke(source))));
        }
    }

    /// <summary>Gets whether a place exists.</summary>
    public bool HasPlaces => _places.Count > 0;

    /// <summary>Returns what is known about a skill that this source offered.</summary>
    public AgentSkillInfo InfoOf(AgentSkill skill) => _offered[skill.Frontmatter.Name];

    /// <summary>Reads every skill, with the ones that lost their name.</summary>
    public async Task<IReadOnlyList<(AgentSkill Skill, AgentSkillInfo Info)>> Read(AgentSkillsSourceContext context, CancellationToken ct)
    {
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        var all = new List<(AgentSkill, AgentSkillInfo)>();
        foreach (var (source, files) in _places)
        {
            var skills = await files.GetSkillsAsync(context, ct).ConfigureAwait(false);
            foreach (var skill in skills.OfType<AgentFileSkill>().Where(skill => source.Only?.Contains(skill.Frontmatter.Name) != false).OrderBy(static skill => skill.Frontmatter.Name, StringComparer.Ordinal))
            {
                var name = skill.Frontmatter.Name;
                var metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (key, value) in skill.Frontmatter.Metadata ?? [])
                {
                    metadata[key] = value?.ToString() ?? "";
                }

                var info = new AgentSkillInfo(name, skill.Frontmatter.Description, source.Name, skill.Path, metadata) { ShadowedBy = owners.GetValueOrDefault(name) };
                owners.TryAdd(name, source.Name);
                all.Add((skill, info));
            }
        }

        return all;
    }

    /// <inheritdoc />
    public override async Task<IList<AgentSkill>> GetSkillsAsync(AgentSkillsSourceContext context, CancellationToken cancellationToken = default)
    {
        var entries = await Read(context, cancellationToken).ConfigureAwait(false);
        var winners = entries.Where(static entry => entry.Info.ShadowedBy is null).ToArray();
        foreach (var (_, info) in winners)
        {
            _offered[info.Name] = info;
        }

        return [.. winners.Select(static entry => entry.Skill)];
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var (_, files) in _places)
            {
                files.Dispose();
            }
        }

        base.Dispose(disposing);
    }
}
