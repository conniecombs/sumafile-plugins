using System.Runtime.Loader;
using System.Text.Json;
using SimpleFile.PluginSdk;
using Xunit;

namespace SumaFile.Plugins.Tests;

public sealed class ReportCommandTests : IDisposable
{
    private const string FileMix = "SumaFile.FileMix";
    private const string TextInspector = "SumaFile.TextInspector";
    private readonly string _folder = Directory.CreateTempSubdirectory("sumafile-commands-").FullName;

    [Theory]
    [InlineData(FileMix, "File mix", ".txt   ·   1   ·   3 bytes")]
    [InlineData(TextInspector, "Text inspector", "UTF-8 without BOM")]
    public async Task PackagedCommandRunsAloneAndOnlyWhenActive(string project, string title, string expected)
    {
        using var package = new Package(project);
        var file = Path.Combine(_folder, "sample.txt");
        File.WriteAllText(file, "abc");
        var command = new PluginCommandContext(package.CommandId, null, [file]);
        var host = new ReportHost(package.Id);
        using var cts = new CancellationTokenSource();

        await package.Handler.ExecuteAsync(command, cts.Token);
        await package.Plugin.ActivateAsync(host, default);
        await package.Handler.ExecuteAsync(command with { CommandId = "unrelated" }, cts.Token);
        Assert.Empty(host.Messages);
        Assert.Empty(host.Notifications);

        await package.Handler.ExecuteAsync(command, cts.Token);
        await package.Plugin.DeactivateAsync();
        await package.Handler.ExecuteAsync(command, cts.Token);
        var message = Assert.Single(host.Messages);
        Assert.Equal(title, message.Title);
        Assert.Contains(expected, message.Text);
        Assert.Equal(cts.Token, message.Token);
        Assert.Empty(host.Notifications);
    }

    [Theory]
    [InlineData(FileMix, "Open a folder or select files to summarize.")]
    [InlineData(TextInspector, "Select one available text file. Links and online-only files are skipped.")]
    public async Task CancellationPropagatesAndBadSelectionNotifiesOnce(string project, string expectedError)
    {
        using var package = new Package(project);
        var host = new ReportHost(package.Id);
        await package.Plugin.ActivateAsync(host, default);
        var empty = new PluginCommandContext(package.CommandId, null, []);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => package.Handler.ExecuteAsync(empty, new CancellationToken(true)));
        Assert.Empty(host.Notifications);

        await package.Handler.ExecuteAsync(empty, default);
        Assert.Equal((expectedError, true), Assert.Single(host.Notifications));
        Assert.Empty(host.Messages);
        await package.Plugin.DeactivateAsync();
    }

    [Theory]
    [InlineData(FileMix, TextInspector)]
    [InlineData(TextInspector, FileMix)]
    public async Task UnloadingOnePackageLeavesTheOtherCommandUsable(string keep, string remove)
    {
        using var survivor = new Package(keep);
        var host = new ReportHost(survivor.Id);
        await survivor.Plugin.ActivateAsync(host, default);
        var file = Path.Combine(_folder, "one.txt");
        File.WriteAllText(file, "abc");
        using (var other = new Package(remove))
        {
            var otherHost = new ReportHost(other.Id);
            await other.Plugin.ActivateAsync(otherHost, default);
            var command = new PluginCommandContext(other.CommandId, null, [file]);
            await survivor.Handler.ExecuteAsync(command, default);
            await other.Handler.ExecuteAsync(command, default);
            Assert.Empty(host.Messages);
            Assert.Single(otherHost.Messages);
            await other.Plugin.DeactivateAsync();
        }

        await survivor.Handler.ExecuteAsync(new(survivor.CommandId, _folder, [file]), default);
        Assert.Single(host.Messages);
        Assert.Empty(host.Notifications);
        await survivor.Plugin.DeactivateAsync();
    }

    // Use the exact archive and manifest entry point, without probing any other plugin folder.
    private sealed class Package : IDisposable
    {
        private readonly AssemblyLoadContext _context;

        public Package(string project)
        {
            using var zip = PluginSharedUiTests.OpenMarketplaceArchive(project);
            using var manifest = zip.GetEntry("plugin.json")!.Open();
            using var json = JsonDocument.Parse(manifest);
            var root = json.RootElement;
            Id = root.GetProperty("id").GetString()!;
            var command = root.GetProperty("contributions").GetProperty("commands")[0].GetProperty("id").GetString();
            CommandId = $"plugin:{Id}:{command}";
            var ui = root.GetProperty("ui");
            Assert.True(ui.GetProperty("loadFromMemory").GetBoolean());
            using var dll = zip.GetEntry(ui.GetProperty("assembly").GetString()!)!.Open();
            using var bytes = new MemoryStream();
            dll.CopyTo(bytes);
            bytes.Position = 0;
            _context = new AssemblyLoadContext(project, isCollectible: true);
            var assembly = _context.LoadFromStream(bytes);
            var type = assembly.GetType(ui.GetProperty("entryType").GetString()!, throwOnError: true)!;
            Plugin = Assert.IsAssignableFrom<IPlugin>(Activator.CreateInstance(type));
            Handler = Assert.IsAssignableFrom<ICommandHandler>(Plugin);
        }

        public string Id { get; }
        public string CommandId { get; }
        public IPlugin Plugin { get; }
        public ICommandHandler Handler { get; }
        public void Dispose() => _context.Unload();
    }

    private sealed class ReportHost(string pluginId) : IPluginHost, IPluginDialogs
    {
        public string PluginId => pluginId;
        public IPluginDialogs Dialogs => this;
        public List<(string Title, string Text, CancellationToken Token)> Messages { get; } = [];
        public List<(string Text, bool IsError)> Notifications { get; } = [];

        public Task ShowMessageAsync(string title, string message, CancellationToken ct)
        {
            Messages.Add((title, message, ct));
            return Task.CompletedTask;
        }

        public void Notify(string message, bool isError) => Notifications.Add((message, isError));
        public Task<bool> ConfirmAsync(string title, string message, string confirmLabel, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> PickFolderAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<PluginDialogResult> ShowDialogAsync(object contentDialog, CancellationToken ct) => throw new NotSupportedException();
        public IPluginSettings Settings => throw new NotSupportedException();
        public IPluginProgress Progress => throw new NotSupportedException();
        public IPluginWorkspace Workspace => throw new NotSupportedException();
        public IPluginLogger Logger => throw new NotSupportedException();
        public IPluginWindows Windows => throw new NotSupportedException();
        public IPluginPanels Panels => throw new NotSupportedException();
        public IPluginDecorations Decorations => throw new NotSupportedException();
        public Task<T> InvokeBackendAsync<T>(string method, object? args, CancellationToken ct) => throw new NotSupportedException();
        public IDisposable OnBackendEvent<T>(string eventName, Action<T> handler) => throw new NotSupportedException();
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
