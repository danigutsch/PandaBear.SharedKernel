using SharedKernel.Forge.Tool;

return await new ForgeCommandLine()
    .Create(Environment.CurrentDirectory)
    .Parse(args)
    .InvokeAsync()
    .ConfigureAwait(false);
