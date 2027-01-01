using SharedKernel.Testing.CodeFixRunner;

return await CodeFixRunnerCommandLine.Create(Environment.CurrentDirectory, CodeFixRunnerCommandLine.Runner.Run)
    .Parse(args)
    .InvokeAsync()
    .ConfigureAwait(false);
