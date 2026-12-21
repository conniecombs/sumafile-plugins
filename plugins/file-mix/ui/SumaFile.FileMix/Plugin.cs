using SimpleFile.PluginSdk;
using SumaFile.Plugins.Reports;

namespace SumaFile.FileMix;

public sealed class Plugin : IPlugin, ICommandHandler
{
    private IPluginHost? _host;

    public Task ActivateAsync(IPluginHost host, CancellationToken ct)
    {
        _host = host;
        return Task.CompletedTask;
    }

    public Task DeactivateAsync()
    {
        _host = null;
        return Task.CompletedTask;
    }

    public Task ExecuteAsync(PluginCommandContext context, CancellationToken ct) =>
        ReportCommand.ExecuteAsync(_host, context, "plugin:com.sumafile.filemix:summarize", "File mix", Report.Describe, ct);
}
