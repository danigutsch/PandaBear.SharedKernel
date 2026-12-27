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

    /// <summary>
    /// Creates a step for a <c>git-credential</c> beside an executable with the target <c>bin/installed</c>, which has the alias <c>alias</c>. The links
    /// <c>linked</c> and <c>second</c> stand beside it, and <c>second</c> leads to <c>linked</c>.
    /// </summary>
    /// <param name="git">The home directory.</param>
    /// <param name="helper">The name of the helper below <c>bin</c>, or its command, in which <c>{home}</c> becomes the path of the home directory.</param>
    /// <param name="target">What <c>linked</c> holds. A <c>~</c> in it becomes the path of the home directory.</param>
    /// <param name="isExecutable">Whether <c>bin/installed</c> is declared executable.</param>
    /// <param name="mayBeMissing">Whether <c>linked</c> may lead to nothing.</param>
    public static HomeFilesStep LinkedCredentialStep(GitScenario git, string helper, string target, bool isExecutable = true, bool mayBeMissing = false)
    {
        var command = helper.Contains('/', StringComparison.Ordinal) ? helper.Replace("{home}", git.Home.Home, StringComparison.Ordinal) : $"!~/bin/{helper}";
        git.Home.WithSource("credential", $"[credential \"{GitScenario.Address}\"]\n\thelper = {command} get\n").WithSource("tool", "#!/bin/sh\n");
        return git.Home.Step(new HomeFilesDeclaration(
            [new HomeFile("credential", "helper", "git-credential"), new HomeFile("tool", "bin/installed", "managed", isExecutable, alias: "alias")],
            linkDirectory: "bin",
            links: [new HomeLink("linked", target.Replace("~", git.Home.Home, StringComparison.Ordinal), mayBeMissing), new HomeLink("second", "linked")],
            git: new GitDeclaration(GitScenario.Recovery, credentials: [new GitCredentialDeclaration(GitScenario.Address, "helper", "reset")])));
    }
}
