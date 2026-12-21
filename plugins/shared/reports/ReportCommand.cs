using SimpleFile.PluginSdk;

namespace SumaFile.Plugins.Reports;

/// <summary>Run a report off the UI thread and leave dialog dispatch to the host.</summary>
internal static class ReportCommand
{
    public static async Task ExecuteAsync(
        IPluginHost? host,
        PluginCommandContext context,
        string commandId,
        string title,
        Func<string?, IReadOnlyList<string>, CancellationToken, string> describe,
        CancellationToken ct)
    {
        if (host is null || context.CommandId != commandId) return;
        try
        {
            var message = await Task.Run(() => describe(context.ActivePath, context.SelectedPaths, ct), ct);
            await host.Dialogs.ShowMessageAsync(title, message, ct);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            host.Dialogs.Notify(ex.Message, isError: true);
        }
    }
}
