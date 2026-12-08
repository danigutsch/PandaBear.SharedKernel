using SharedKernel.Inventory.Tool;

return await InventoryCommandLine.Create().Parse(args).InvokeAsync().ConfigureAwait(false);
