namespace SharedKernel.AI.Repositories.Tests.Unit;

/// <summary>The pack <c>packs/agent-work</c> of this repository.</summary>
internal static class AgentWorkPack
{
    /// <summary>Reads a file of the pack.</summary>
    public static string Read(string file) => File.ReadAllText(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "packs", "agent-work", file));
}
