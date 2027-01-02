using System.CommandLine;
using System.CommandLine.Parsing;
using System.Globalization;
using SharedKernel.CommandLine;
using SharedKernel.InputNormalization;
using SharedKernel.Repositories;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the commands that read and change the roadmap files.</summary>
internal static class RoadmapCommands
{
    private const int DefaultLimit = 10;

    /// <summary>Creates <c>init</c>.</summary>
    public static Command CreateInitCommand(RootOption root)
    {
        Command command = new("init", "Create the missing roadmap structure files. Existing files are kept.") { root };
        CommandExecution.SetGuardedAction(command, (parseResult, output, _, _) =>
            Task.FromResult(Init(root.GetDirectory(parseResult), output)));
        return command;
    }

    /// <summary>Creates <c>verify</c>.</summary>
    public static Command CreateVerifyCommand(RootOption root)
    {
        Command command = new("verify", "Verify the roadmap structure, configuration, and items.") { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
            await Verify(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>diff</c>.</summary>
    public static Command CreateDiffCommand(RootOption root)
    {
        Command command = new("diff", "Report drift between the roadmap files and the expected structure.") { root };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) =>
            await Diff(root.GetExistingDirectory(parseResult), output, error, ct).ConfigureAwait(false));
        return command;
    }

    /// <summary>Creates <c>set</c>.</summary>
    public static Command CreateSetCommand(RootOption root)
    {
        string[] keys = [RoadmapConfigSetter.GitHubRepositoryKey];
        Argument<string> key = new("key")
        {
            Description = $"Configuration key: {string.Join(", ", keys)}.",
            HelpName = "key"
        };
        key.AcceptOnlyFromAmong(keys);
        Argument<string> value = new("value")
        {
            Description = "Value to store, such as owner/repository."
        };
        Command command = new("set", "Set a roadmap configuration value.") { key, value, root };
        CommandExecution.SetGuardedAction(command, (parseResult, output, _, _) => Task.FromResult(Set(
            root.GetExistingDirectory(parseResult),
            parseResult.GetRequiredValue(key),
            parseResult.GetRequiredValue(value),
            output)));
        return command;
    }

    /// <summary>Creates <c>get</c>.</summary>
    public static Command CreateGetCommand(RootOption root)
    {
        Argument<string> query = new("query")
        {
            Description = $"One of: {string.Join(", ", RoadmapQuery.Names)}.",
            HelpName = "query"
        };
        query.AcceptOnlyFromAmong([.. RoadmapQuery.Names]);
        Argument<string?> value = new("value")
        {
            Description = "The item ID for blockers-of, the tag for by-tag, or the label for by-label.",
            Arity = ArgumentArity.ZeroOrOne,
        };
        Option<string> type = new("--type")
        {
            Description = "Only list items of this roadmap type."
        };
        Option<int> limit = new("--limit")
        {
            Description = "Maximum number of items to list.",
            DefaultValueFactory = _ => DefaultLimit,
            CustomParser = ParseLimit,
        };
        Command command = new("get", "List open roadmap items or roadmap metadata.") { query, value, type, limit, root };
        command.Validators.Add(result => ValidateQueryValue(result, query, value));
        CommandExecution.SetGuardedAction(command, (parseResult, output, _, _) => Task.FromResult(Get(
            root.GetExistingDirectory(parseResult),
            parseResult.GetRequiredValue(query),
            parseResult.GetValue(value),
            parseResult.GetValue(type),
            parseResult.GetValue(limit),
            output)));
        return command;
    }

    private static int ParseLimit(ArgumentResult result)
    {
        var token = result.Tokens.Count == 1 ? result.Tokens[0].Value : string.Empty;
        if (int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) && limit > 0)
        {
            return limit;
        }

        result.AddError($"--limit must be a positive whole number: {token}");
        return DefaultLimit;
    }

    private static void ValidateQueryValue(CommandResult result, Argument<string> query, Argument<string?> value)
    {
        // WHY: Read raw tokens: converting the query here would skip its allowed-value validation.
        var queryTokens = result.GetResult(query)?.Tokens;
        var queryName = queryTokens is [var queryToken] ? queryToken.Value : null;
        if (queryName is null || !RoadmapQuery.Names.Contains(queryName, StringComparer.Ordinal))
        {
            return;
        }

        var valueTokens = result.GetResult(value)?.Tokens;
        var valueToken = valueTokens is [var token] ? token.Value : null;
        var valueName = queryName switch
        {
            "blockers-of" => "an item ID",
            "by-tag" => "a tag",
            "by-label" => "a label",
            _ => null,
        };
        if (valueName is not null && valueToken is null)
        {
            result.AddError($"get {queryName} requires {valueName}.");
        }
        else if (valueName is null && valueToken is not null)
        {
            result.AddError($"get {queryName} does not take a value; found '{valueToken}'.");
        }
    }

    /// <summary>Creates the missing repository roadmap structure and lists the paths it created.</summary>
    private static int Init(string rootPath, TextWriter output)
    {
        var createdPaths = RoadmapInitializer.Initialize(rootPath);
        if (createdPaths.Count == 0)
        {
            output.WriteLine("Repository roadmap structure is already initialized.");
            return 0;
        }

        output.WriteLine("Initialized repository roadmap structure:");
        foreach (var path in createdPaths)
        {
            output.WriteLine($"- {ControlCharacters.Escape(path)}");
        }

        return 0;
    }

    private static async Task<int> Verify(string rootPath, TextWriter output, TextWriter error, CancellationToken ct) =>
        await VerificationReport.Write(RoadmapVerifier.Verify(rootPath), "Repository config is valid.", "Repository config verification failed:", output, error, ct).ConfigureAwait(false);

    private static async Task<int> Diff(string rootPath, TextWriter output, TextWriter error, CancellationToken ct) =>
        await VerificationReport.Write(RoadmapVerifier.Verify(rootPath), "Repository config has no drift.", "Repository config drift:", output, error, ct).ConfigureAwait(false);

    /// <summary>Sets one repository configuration value identified by <paramref name="key"/>.</summary>
    private static int Set(string rootPath, string key, string value, TextWriter output)
    {
        RoadmapConfigSetter.Set(rootPath, key, value);
        output.WriteLine($"Updated {ControlCharacters.Escape(key)}.");
        return 0;
    }

    private static int Get(string rootPath, string query, string? value, string? type, int limit, TextWriter output)
    {
        // WHY: The command tree accepts only known queries and requires a value exactly for blockers-of, by-tag, and by-label.
        RoadmapQuery.Write(RoadmapProject.Load(rootPath), query, value, type, limit, output);
        return 0;
    }
}
