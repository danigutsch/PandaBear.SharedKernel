using SharedKernel.ServiceRecovery.Tool;

return await RecoveryCommand.Create().Parse(args).InvokeAsync().ConfigureAwait(false);
