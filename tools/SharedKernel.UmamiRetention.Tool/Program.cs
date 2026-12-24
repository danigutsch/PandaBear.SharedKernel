using SharedKernel.UmamiRetention.Tool;

return await UmamiRetentionCommandLine
    .Create(Environment.GetEnvironmentVariable, TimeProvider.System)
    .Parse(args)
    .InvokeAsync()
    .ConfigureAwait(false);
