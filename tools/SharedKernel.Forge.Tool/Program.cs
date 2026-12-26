using SharedKernel.Forge.Tool;

return await ForgeCommandLine
    .Create(Environment.CurrentDirectory, ForgeToolServices.CreateDefault())
    .Parse(args)
    .InvokeAsync()
    .ConfigureAwait(false);
