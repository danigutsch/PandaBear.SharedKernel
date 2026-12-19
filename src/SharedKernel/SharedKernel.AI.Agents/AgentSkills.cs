using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents;

/// <summary>The skills that an agent can load when it needs them, in the Agent Skills format: one directory with a <c>SKILL.md</c> for each.</summary>
/// <param name="Directory">The directory with the skills. Use a checkout that the agent cannot change, or it could rewrite its own rules.</param>
/// <param name="Sandbox">Where the scripts of skills run.</param>
/// <param name="Command">The image, workspace and limits for scripts. Its arguments and assets are replaced.</param>
public sealed record AgentSkills(string Directory, ICommandSandbox Sandbox, SandboxCommand Command);
