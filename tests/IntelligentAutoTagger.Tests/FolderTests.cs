using SimpleFile.PluginSdk;
using Xunit;

namespace SumaFile.IntelligentAutoTagger.Tests;

public sealed class FolderTests
{
    private static Options Sample(string labels = "Pets=cat|dog, Landscape") =>
        new("model", Options.ParseLabels(labels), 1, 3) { AllowAutomatic = true };

    [Fact]
    public void AliasesShareTheStrongestScoreAndKeepLibraryIdentity()
    {
        var options = Sample().Bind([(7, "PETS"), (8, "Landscape")]);
        var scores = options.Rank([2f, 4f, 0f]);
        Assert.Equal(2, scores.Length);
        Assert.Equal(new Candidate("PETS", "dog", 7), scores[0].Label);
        Assert.Equal("Landscape", scores[1].Label.Name);
        Assert.Equal(2, Sample("Pets=Dog|dog|cat").Labels.Length);
        Assert.Throws<InvalidDataException>(() => Sample("Pets=dog||cat"));
        Assert.Throws<InvalidDataException>(() => Sample("Pets=a|b|c|d|e|f"));
    }

    [Fact]
    public void LibraryAndCombinedModesNeverGuessAmbiguousNames()
    {
        (long, string)[] data = [(1, "Animals"), (2, "animals"), (3, "Beach"), (4, "Pets")];
        var only = (Sample() with { Labels = [], Vocabulary = "library" }).Bind(data);
        Assert.Equal(["Beach", "Pets"], only.Labels.Select(label => label.Name));
        var combined = (Sample() with { Vocabulary = "both" }).Bind(data);
        Assert.Equal(["Pets", "Pets", "Landscape", "Beach"], combined.Labels.Select(label => label.Name));
        Assert.Throws<InvalidDataException>(() => (Sample() with { Vocabulary = "both" })
            .Bind(Enumerable.Range(1, 41).Select(i => ((long)i, i.ToString()))));
    }

    [Fact]
    public void AutoRequiresExplicitPermissionAndSkipsWeakCloseTiedOrUnboundMatches()
    {
        var options = Sample().Bind([(1, "Pets"), (2, "Landscape")]);
        Assert.Throws<InvalidDataException>(() => AutomaticLabels.Scoring(options with { AllowAutomatic = false }));
        Assert.Throws<InvalidDataException>(() => AutomaticLabels.Scoring(Sample()));
        var scoring = AutomaticLabels.Scoring(options with { Floor = 1000, Limit = 1, AutoFloor = 100 });
        Assert.Equal(2, scoring.Limit);
        Assert.Equal(0, scoring.Floor);
        ImageResult Photo(double top, double second, long? id = 1) =>
            new("file", [new(new Candidate("Pets", "cat", id), top), new(new Candidate("Beach", "sea", 2), second)], [], [], null);
        Batch batch = new("fixture", [Photo(.099, .001), Photo(.50, .498), Photo(.7, .7),
            Photo(.8, .4, null), Photo(.6, .3), Photo(.95, .1) with { Error = "bad" }]);
        Assert.Equal(.6, Assert.Single(AutomaticLabels.Select(scoring, batch)).Match.Similarity);
        Assert.Empty(AutomaticLabels.Select(scoring with { Margin = 0 }, new("test", [Photo(.7, .7)])));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void MultiLabelCapIsPerPhotoAndIgnoresReviewLimitAndRunnerUp(int cap)
    {
        var settings = Sample("Sky, Tree, Water, Boat, Lake, Travel, Unknown, Pets=cat|dog")
            .Bind([(1, "Sky"), (2, "Tree"), (3, "Water"), (4, "Boat"), (5, "Lake"), (6, "Travel"), (7, "Pets")]);
        var scoring = AutomaticLabels.Scoring(settings with
            { AutoLimit = cap, AutoFloor = 500, Margin = 1000, Limit = 1, Floor = 1000 });
        // The unbound winner and two Pets terms must not consume extra slots. Lake and Tree tie.
        var matches = scoring.Rank([0f, 2f, 3f, 1f, 2f, -1f, 6f, 5f, 4f]);
        ImageResult first = new("first", matches, [], [], null);
        ImageResult second = new("second", scoring.Rank([0f, -1f, 0f, -1f, -1f, -1f, -1f, -1f, -1f]), [], [], null);
        Batch batch = new("test", [first, second, first with { Path = "bad", Error = "unreadable" }]);
        var chosen = AutomaticLabels.Select(scoring, batch);
        string[] ranked = ["Pets", "Water", "Lake", "Tree", "Boat"];
        Assert.Equal(ranked.Take(cap), chosen.Where(x => x.Image == first).Select(x => x.Match.Label.Name));
        Assert.Equal(["Sky", "Water"], chosen.Where(x => x.Image == second).Select(x => x.Match.Label.Name));
        Assert.Equal(cap + 2, chosen.Length);
        Assert.Empty(AutomaticLabels.Select(scoring with { AutoFloor = 1000 }, batch));
        Assert.Throws<InvalidOperationException>(() => AutomaticLabels.Select(scoring with { AllowAutomatic = false }, batch));
    }

    [Fact]
    public void MultiLabelThresholdIsInclusiveAndSkipsDuplicatesAndInvalidScores()
    {
        Match[] matches = [
            new(new("Wrong", "bad", 3), double.PositiveInfinity),
            new(new("Missing", "missing"), .9),
            new(new("Cat", "cat", 1), .75),
            new(new("Alias", "cat", 1), .74),
            new(new("Beach", "beach", 2), .010),
            new(new("Boat", "boat", 4), .009999),
            new(new("Invalid", "bad", 5), double.NaN)
        ];
        Batch batch = new("test", [new("file", matches, [], [], null)]);
        var chosen = AutomaticLabels.Select(Sample() with { AutoLimit = 5, AutoFloor = 10 }, batch);
        Assert.Equal(["Cat", "Beach"], chosen.Select(x => x.Match.Label.Name));
    }

    [Fact]
    public void QueueOrderAndResumeGuardIncludeFolderContentsAndSettings()
    {
        var root = Directory.CreateTempSubdirectory("queue-");
        try
        {
            var nested = root.CreateSubdirectory("nested");
            foreach (var name in new[] { "b.PNG", "a.jpg", "readme.txt" }) File.WriteAllText(Path.Combine(root.FullName, name), name);
            var tiff = Path.Combine(nested.FullName, "child.tiff");
            File.WriteAllText(tiff, "one");
            var options = Sample();
            var flat = PhotoQueue.Scan(root.FullName, options, false, default);
            Assert.Equal(["a.jpg", "b.PNG"], flat.Paths.Select(path => Path.GetFileName(path)));
            var recursive = options with { Recursive = true };
            var queue = PhotoQueue.Scan(root.FullName, recursive, true, default);
            Assert.Equal(3, queue.Paths.Length);
            var bookmark = new RunBookmark(queue.Signature, 2, true, 1, 0);
            bookmark.Check(PhotoQueue.Scan(root.FullName, recursive, true, default));
            Assert.Throws<InvalidDataException>(() => bookmark.Check(flat));
            Assert.Throws<InvalidDataException>(() => bookmark.Check(PhotoQueue.Scan(root.FullName, recursive with { Margin = 2 }, true, default)));
            var multi = recursive with { AutoLimit = 2 };
            var multiQueue = PhotoQueue.Scan(root.FullName, multi, true, default);
            Assert.Throws<InvalidDataException>(() => bookmark.Check(multiQueue));
            var paused = bookmark with { Signature = multiQueue.Signature };
            paused.Check(PhotoQueue.Scan(root.FullName, multi, true, default));
            Assert.Throws<InvalidDataException>(() => paused.Check(PhotoQueue.Scan(root.FullName, multi with { AutoLimit = 3 }, true, default)));
            Assert.Throws<InvalidDataException>(() => paused.Check(PhotoQueue.Scan(root.FullName, multi with { AutoFloor = 15 }, true, default)));
            Assert.Throws<InvalidDataException>(() => (bookmark with { Next = -1 }).Check(queue));
            File.AppendAllText(tiff, "different");
            Assert.Throws<InvalidDataException>(() => bookmark.Check(PhotoQueue.Scan(root.FullName, recursive, true, default)));
            Assert.ThrowsAny<OperationCanceledException>(() => PhotoQueue.Scan(root.FullName, options, false, new CancellationToken(true)));
        }
        finally { root.Delete(true); }
    }

    [InferenceTests.SampleFact]
    public async Task AutomaticFolderStopsAfterACommittedGroupAndResumesWithNewConsent()
    {
        var root = Directory.CreateTempSubdirectory("auto-folder-");
        var host = new Harness(root.FullName);
        var plugin = new Plugin();
        try
        {
            var input = Path.Combine(Environment.GetEnvironmentVariable("SF_TAGGER_SAMPLES")!, "chelsea.png");
            // Corrupt entries exercise per-file failures without decoding 32 copies of a single fixture.
            for (int i = 0; i < 31; i++) File.WriteAllText(Path.Combine(root.FullName, $"{i:00}.png"), "bad");
            File.Copy(input, Path.Combine(root.FullName, "a.png"));
            File.Copy(input, Path.Combine(root.FullName, "b.png"));
            Task Run(string command) => plugin.ExecuteAsync(new($"plugin:{host.PluginId}:{command}", root.FullName, []), default);
            await plugin.ActivateAsync(host, default);
            await Run("auto-folder");
            Assert.Empty(host.Writes);
            Assert.Equal(0, host.Confirmations);
            host.Values["automatic"] = "true";
            await Run("auto-folder");
            Assert.Empty(host.Writes);
            Assert.Equal(1, host.Confirmations);
            host.Approve = true;
            await Run("auto-folder");
            Assert.Equal("a.png", Path.GetFileName(Assert.Single(host.Writes)));
            var bookmark = await RunBookmark.ReadAsync(host, RunBookmark.Key(root.FullName), default);
            Assert.Equal(32, bookmark?.Next);
            Assert.Equal(31, bookmark?.Errors);
            await plugin.DeactivateAsync();
            plugin = new Plugin();
            await plugin.ActivateAsync(host, default);
            await Run("resume");
            Assert.Equal(3, host.Confirmations);
            Assert.Equal(["a.png", "b.png"], host.Writes.Select(path => Path.GetFileName(path)));
            Assert.Null(await RunBookmark.ReadAsync(host, RunBookmark.Key(root.FullName), default));
            Assert.Contains("Updated 2", host.LastMessage);
        }
        finally
        {
            await plugin.DeactivateAsync();
            root.Delete(true);
        }
    }

    private sealed class Harness(string root) : IPluginHost, IPluginDialogs, IPluginFolderLabels, IPluginLabelFolder,
        IPluginProgress, IPluginOperation, IPluginSettings, IPluginWorkspace
    {
        private CancellationTokenSource _cancel = new();
        public Dictionary<string, string> Values { get; } = new()
        {
            ["model"] = Environment.GetEnvironmentVariable("SF_TAGGER_MODEL")!,
            ["labels"] = "Cat, Dog", ["autoFloor"] = "1", ["margin"] = "0"
        };
        public List<string> Writes { get; } = [];
        public int Confirmations { get; private set; }
        public bool Approve { get; set; }
        public string LastMessage { get; private set; } = "";
        public string Root => root;
        public string ActivePath => root;
        public IReadOnlyList<string> SelectedPaths => [];
        public event EventHandler? Changed { add { } remove { } }
        public Task NavigateAsync(string path, CancellationToken ct) => throw new NotSupportedException();
        public Task RefreshAsync(CancellationToken ct) => throw new NotSupportedException();
        public IPluginDialogs Dialogs => this;
        public IPluginProgress Progress => this;
        public IPluginSettings Settings => this;
        public IPluginWorkspace Workspace => this;
        public IPluginLogger Logger => throw new NotSupportedException();
        public IPluginWindows Windows => throw new NotSupportedException();
        public IPluginPanels Panels => throw new NotSupportedException();
        public IPluginDecorations Decorations => throw new NotSupportedException();
        public string PluginId => "com.sumafile.intelligentautotagger";
        public Task<T> InvokeBackendAsync<T>(string method, object? args, CancellationToken ct) => throw new NotSupportedException();
        public IDisposable OnBackendEvent<T>(string eventName, Action<T> handler) => throw new NotSupportedException();
        public Task<string?> GetAsync(string key, CancellationToken ct) => Task.FromResult(Values.GetValueOrDefault(key));
        public Task SetAsync(string key, string value, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Values[key] = value;
            return Task.CompletedTask;
        }
        public Task<PluginLabel[]> ListLabelsAsync(CancellationToken ct) =>
            Task.FromResult<PluginLabel[]>([new(1, "Cat"), new(2, "Dog")]);
        public Task<int> AddLabelsAsync(PluginLabelAddition[] additions, CancellationToken ct)
        {
            foreach (var item in additions)
            {
                Assert.Equal("Cat", Assert.Single(item.Labels).Name);
                Writes.Add(item.Path);
            }
            if (Writes.Count == 1) _cancel.Cancel();
            return Task.FromResult(additions.Length);
        }
        public Task<IPluginLabelFolder?> ConfirmLabelFolderAsync(string folder, bool recursive, bool automatic, CancellationToken ct)
        {
            Confirmations++;
            Assert.True(automatic);
            Assert.Equal(root, folder);
            return Task.FromResult<IPluginLabelFolder?>(Approve ? this : null);
        }
        public Task<PluginDialogResult> ShowDialogAsync(object contentDialog, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ConfirmAsync(string title, string message, string confirmLabel, CancellationToken ct) => throw new NotSupportedException();
        public Task ShowMessageAsync(string title, string message, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> PickFolderAsync(CancellationToken ct) => throw new NotSupportedException();
        public void Notify(string message, bool isError) => LastMessage = message;
        public IPluginOperation Begin(string title)
        {
            _cancel.Dispose();
            _cancel = new();
            return this;
        }
        public CancellationToken CancellationToken => _cancel.Token;
        public void Report(long current, long total, string? detail) { }
        public void Complete() { }
        public void Fail(string message) => LastMessage = message;
        public void Dispose() { }
    }
}
