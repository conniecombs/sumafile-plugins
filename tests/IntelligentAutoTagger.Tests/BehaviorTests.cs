using SimpleFile.PluginSdk;
using Xunit;

namespace SumaFile.IntelligentAutoTagger.Tests;

public sealed class BehaviorTests
{
    private static Options Sample(int floor = 0, int limit = 3) =>
        new("unused", Options.ParseLabels("Birds=a small bird, Pets, Sky"), floor, limit);

    [Fact]
    public void ManifestMatchesEntryPointAndSdk()
    {
        using var stream = Options.Resource("plugin.json");
        using var doc = System.Text.Json.JsonDocument.Parse(stream);
        Assert.Equal(typeof(Plugin).FullName, doc.RootElement.GetProperty("ui").GetProperty("entryType").GetString());
        var sdk = typeof(IPlugin).Assembly.GetName().Version!;
        Assert.Equal(sdk.ToString(3), doc.RootElement.GetProperty("sdkVersion").GetString());
        var perms = doc.RootElement.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ToArray();
        Assert.DoesNotContain("network", perms);
        Assert.Contains("add-selected-labels", perms);
    }

    private sealed class Settings(Dictionary<string, string> data) : IPluginSettings
    {
        public Task<string?> GetAsync(string key, CancellationToken ct) => Task.FromResult(data.GetValueOrDefault(key));
        public Task SetAsync(string key, string value, CancellationToken ct) => throw new NotSupportedException();
    }

    [Fact]
    public async Task UnsetValuesInheritTheDisplayedSettings()
    {
        var values = new Dictionary<string, string>();
        var settings = new Settings(values);
        await Assert.ThrowsAsync<InvalidDataException>(() => Options.ReadAsync(settings, default));
        values["model"] = "local";
        var defaults = await Options.ReadAsync(settings, default);
        Assert.Equal(16, defaults.Labels.Length);
        Assert.Equal(1, defaults.Floor);
        Assert.Equal(3, defaults.Limit);
        Assert.False(defaults.AllowAutomatic);
        Assert.False(defaults.Recursive);
        Assert.Equal(1, defaults.AutoLimit);
        Assert.Equal(10, defaults.AutoFloor);
        Assert.Equal(10, defaults.Margin);
        Assert.Equal("cpu", defaults.Device);
        values["limit"] = "6";
        await Assert.ThrowsAsync<InvalidDataException>(() => Options.ReadAsync(settings, default));
        values["limit"] = "1";
        values["floor"] = "999";
        Assert.Equal(999, (await Options.ReadAsync(settings, default)).Floor);
        values["floor"] = "-10";
        await Assert.ThrowsAsync<InvalidDataException>(() => Options.ReadAsync(settings, default));
    }

    [Theory]
    [InlineData("autoLimit", "0")]
    [InlineData("autoLimit", "6")]
    [InlineData("autoLimit", "1.5")]
    [InlineData("autoFloor", "0")]
    [InlineData("autoFloor", "1001")]
    [InlineData("autoFloor", "NaN")]
    public async Task RejectsInvalidAutomaticLimitsAndScores(string key, string value)
    {
        var settings = new Settings(new() { ["model"] = "local", [key] = value });
        await Assert.ThrowsAsync<InvalidDataException>(() => Options.ReadAsync(settings, default));
    }

    [Fact]
    public async Task ReadsTheAutomaticCapAndFloorSeparatelyFromReviewSettings()
    {
        var settings = new Settings(new()
        {
            ["model"] = "local", ["autoLimit"] = "5", ["autoFloor"] = "1000",
            ["limit"] = "1", ["floor"] = "0"
        });
        var options = await Options.ReadAsync(settings, default);
        Assert.Equal(5, options.AutoLimit);
        Assert.Equal(1000, options.AutoFloor);
        Assert.Equal(1, options.Limit);
        Assert.Equal(0, options.Floor);
        Assert.False(options.AllowAutomatic);
    }

    [Fact]
    public void KeepsTheHostSpellingAndAvoidsAmbiguousOrMissingLabels()
    {
        var bound = Sample().Bind([(1, "BIRDS"), (2, "Pets"), (3, "PETs"), (4, "Important")]);
        Assert.Equal(new Candidate("BIRDS", "a small bird", 1), bound.Labels[0]);
        Assert.Null(bound.Labels[1].Id);
        Assert.Null(bound.Labels[2].Id);
        Assert.DoesNotContain(bound.Labels, item => item.Name == "Important");
    }

    [Theory]
    [InlineData("cat, CAT")]
    [InlineData(",,")]
    [InlineData("a=b=c")]
    [InlineData("Cats=")]
    [InlineData("=Bird")]
    [InlineData("Dogs=<eos>")]
    [InlineData("co\nffee")]
    public void RejectsInvalidLabelLists(string text) =>
        Assert.Throws<InvalidDataException>(() => Options.ParseLabels(text));

    [Fact]
    public void BoundsVocabularyAndLength()
    {
        Assert.Throws<InvalidDataException>(() => Options.ParseLabels(new string('a', 73)));
        var many = string.Join(",", Enumerable.Range(0, 41));
        Assert.Throws<InvalidDataException>(() => Options.ParseLabels(many));
    }

    [Fact]
    public void SigmoidSupportsMultipleMatchesAndAbstention()
    {
        var matches = Sample(500).Rank([0, 2, -0.001f]);
        Assert.Equal(2, matches.Length);
        Assert.Equal("Pets", matches[0].Label.Name);
        Assert.Equal(0.880797d, matches[0].Similarity, 6);
        Assert.Equal(0.5, matches[1].Similarity);
        Assert.Empty(Sample(501).Rank([0, -1, -50]));
        Assert.Single(Sample(0, 1).Rank([0, 3, 1]));
        Assert.Empty(Sample().Rank([float.NaN, float.PositiveInfinity, float.NegativeInfinity]));
        Assert.Throws<InvalidDataException>(() => Sample().Rank([0]));
    }

    [Fact]
    public void ConvertsBgraToNormalizedPlanarRgb()
    {
        float[] values = new float[6];
        new LocalImage([0, 255, 255, 255, 255, 0, 0, 255], []).WriteTensor(values);
        Assert.Equal(new float[] { 1, -1, 1, -1, -1, 1 }, values);
    }

    [Theory]
    [InlineData(@"\\host\share\image.jpg")]
    [InlineData(@"\\?\C:\image.jpg")]
    [InlineData(@"R:\image.jpg:stream")]
    [InlineData("relative.jpg")]
    [InlineData("remote://bucket/image.png")]
    public void RejectsNonlocalPathsBeforeOpening(string path) =>
        Assert.Throws<InvalidDataException>(() => LocalImage.RequireLocal(path));

    [Fact]
    public async Task StopsBeforeOpeningModelsWhenCancelledOrOverLimit()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Siglip.AnalyzeAsync(Sample(), ["file.jpg"], _ => { }, new CancellationToken(true)));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            Siglip.AnalyzeAsync(Sample(), new string[33], _ => { }, default));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            Siglip.AnalyzeAsync(Sample(), [], _ => { }, default));
    }

    [Fact]
    public async Task RejectsUnknownModelPackBeforeLoadingNativeCode()
    {
        var directory = Directory.CreateTempSubdirectory("tagger-pack-");
        var file = Path.Combine(directory.FullName, "model_quantized.onnx");
        try
        {
            await File.WriteAllBytesAsync(file, [1, 2, 3]);
            await Assert.ThrowsAsync<InvalidDataException>(() => Siglip.AnalyzeAsync(
                Sample() with { Folder = directory.FullName }, ["file.jpg"], _ => { }, default));
        }
        finally { File.Delete(file); directory.Delete(); }
    }
}
