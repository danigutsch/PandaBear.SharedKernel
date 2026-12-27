using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Creates a step for one file of a Git kind other than the global configuration.</summary>
[UnsupportedOSPlatform("windows")]
internal static class GitFileScenario
{
    /// <summary>The target of a template and of an include.</summary>
    public const string Target = ".gitconfig";

    /// <summary>A template with a signing key and the include of the identity.</summary>
    public const string Template = "[user]\n\tsigningKey = {{gitSigningKey}}\n[include]\n\tpath = ~/.config/git/identity\n";

    private static readonly string[] Keys = ["~/.ssh/first.pub", "~/.ssh/second.pub", "~/.ssh/third.pub"];

    /// <summary>Creates a step for a <c>git-template</c>.</summary>
    public static HomeFilesStep TemplateStep(GitScenario git, string template = Template, GitDeclaration? declaration = null)
    {
        git.Home.WithSource("template", template);
        return git.Home.Step(new HomeFilesDeclaration(
            [new HomeFile("template", Target, "git-template")],
            git: declaration ?? new GitDeclaration(GitScenario.Recovery, identity: GitScenario.Identity, signingKeys: Keys)));
    }

    /// <summary>Creates a step for a <c>git-include</c> over an installed configuration, or none.</summary>
    public static HomeFilesStep IncludeStep(GitScenario git, string source, string? original)
    {
        git.Home.WithSource("include", source);
        if (original is not null)
        {
            git.With(Target, original);
        }

        return git.Home.Step(new HomeFilesDeclaration([new HomeFile("include", Target, "git-include")], git: new GitDeclaration(GitScenario.Recovery)));
    }

    /// <summary>Creates a step for a <c>git-credential</c> beside an executable with the target <c>installed</c>.</summary>
    public static HomeFilesStep CredentialStep(GitScenario git, string source)
    {
        git.Home.WithSource("credential", source).WithSource("tool", "#!/bin/sh\n");
        return git.Home.Step(new HomeFilesDeclaration(
            [new HomeFile("credential", "helper", "git-credential"), new HomeFile("tool", "installed", "managed", executable: true)],
            git: new GitDeclaration(GitScenario.Recovery, credentials: [new GitCredentialDeclaration(GitScenario.Address, "helper", "reset")])));
    }
}
