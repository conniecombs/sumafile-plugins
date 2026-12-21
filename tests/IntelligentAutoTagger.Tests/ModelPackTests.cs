using System.Net;
using System.Security.Cryptography;
using Xunit;

namespace SumaFile.IntelligentAutoTagger.Tests;

public sealed class ModelPackTests
{
    private static readonly byte[] Graph = [1, 2, 3, 4];
    private static readonly byte[] Tokenizer = [5, 6];
    private static ModelAsset Asset(string name, byte[] body) =>
        new(name, body.Length, Convert.ToHexString(SHA256.HashData(body)), new Uri($"https://models.invalid/{name}"));
    private static readonly ModelPack Pack = new("Test", 224, Asset("model_quantized.onnx", Graph), Asset("tokenizer.json", Tokenizer));

    private sealed class Fixture(byte[] graph) : HttpMessageHandler
    {
        internal int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Requests++;
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Contains(request.RequestUri, new[] { Pack.Graph.Url, Pack.Tokenizer.Url });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(request.RequestUri == Pack.Graph.Url ? graph : Tokenizer)
            });
        }
    }

    [Fact]
    public void EmbeddedGraphAndTokenizerArePinnedWithinEachRevision()
    {
        Assert.Equal([224, 384], ModelPacks.Available.Select(p => p.Side));
        foreach (var pack in ModelPacks.Available)
        {
            Assert.InRange(pack.TotalBytes, 350_000_000L, 500_000_000L);
            foreach (var asset in new[] { pack.Graph, pack.Tokenizer })
            {
                Assert.Equal(Uri.UriSchemeHttps, asset.Url.Scheme);
                Assert.Equal("huggingface.co", asset.Url.Host);
                Assert.Matches("/resolve/[0-9a-f]{40}/", asset.Url.AbsolutePath);
                Assert.EndsWith("/" + asset.FileName, asset.Url.AbsolutePath, StringComparison.Ordinal);
                Assert.Matches("^[0-9A-F]{64}$", asset.Digest);
            }
            Assert.Equal(pack.Graph.Url.Segments[4], pack.Tokenizer.Url.Segments[4]);
        }
    }

    [Fact]
    public async Task VerifiedPackIsPublishedAtomicallyAndReusedOffline()
    {
        var root = Directory.CreateTempSubdirectory("tagger-download-");
        string destination = Path.Combine(root.FullName, Pack.FolderName);
        var handler = new Fixture(Graph);
        using var client = new HttpClient(handler);
        try
        {
            long last = 0;
            var path = await ModelPacks.InstallAsync(client, Pack, root.FullName, (current, total, _) =>
            {
                Assert.False(Directory.Exists(destination));
                Assert.InRange(current, last, total);
                last = current;
            }, default);
            Assert.Equal(destination, path);
            Assert.Equal(Pack.TotalBytes, last);
            await ModelPacks.VerifyAsync(path, Pack, default);
            Assert.Equal(path, await ModelPacks.InstallAsync(client, Pack, root.FullName, (_, _, _) => { }, default));
            Assert.Equal(2, handler.Requests);
            var graph = Path.Combine(path, Pack.Graph.FileName);
            await File.WriteAllBytesAsync(graph, [0, 0, 0, 0]);
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                ModelPacks.InstallAsync(client, Pack, root.FullName, (_, _, _) => { }, default));
            Assert.Equal(new byte[4], await File.ReadAllBytesAsync(graph));
            Assert.Equal(2, handler.Requests);
        }
        finally
        {
            File.Delete(Path.Combine(destination, Pack.Graph.FileName));
            File.Delete(Path.Combine(destination, Pack.Tokenizer.FileName));
            if (Directory.Exists(destination)) Directory.Delete(destination);
            root.Delete();
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task RejectsTruncationDigestMismatchAndExcessBytesWithoutPublishing(int length)
    {
        var root = Directory.CreateTempSubdirectory("tagger-invalid-");
        using var client = new HttpClient(new Fixture(new byte[length]));
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                ModelPacks.InstallAsync(client, Pack, root.FullName, (_, _, _) => { }, default));
            Assert.Empty(root.EnumerateFileSystemInfos());
        }
        finally { root.Delete(); }
    }

    [Fact]
    public async Task CancellationCleansStagingAndNeverRequestsSecondFile()
    {
        var root = Directory.CreateTempSubdirectory("tagger-cancel-");
        var handler = new Fixture(Graph);
        using var client = new HttpClient(handler);
        using var stop = new CancellationTokenSource();
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                ModelPacks.InstallAsync(client, Pack, root.FullName, (bytes, _, _) =>
                {
                    if (bytes >= Tokenizer.Length) stop.Cancel();
                }, stop.Token));
            Assert.Equal(1, handler.Requests);
            Assert.Empty(root.EnumerateFileSystemInfos());
        }
        finally { root.Delete(); }
    }

    [Fact]
    public async Task RejectsRemoteDestinationBeforeSendingRequest()
    {
        var handler = new Fixture(Graph);
        using var client = new HttpClient(handler);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            ModelPacks.InstallAsync(client, Pack, @"\\server\share", (_, _, _) => { }, default));
        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public async Task SessionCanBeReleasedTwiceAndCannotRestartAfterDisable()
    {
        var engine = new SiglipEngine();
        await engine.DisposeAsync();
        await engine.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            engine.AnalyzeAsync(new Options("unused", Options.ParseLabels("Cat"), 1, 1), ["x.jpg"], _ => { }, default));
        Assert.Equal(0, engine.LoadCount);
    }

    [InferenceTests.SampleFact]
    public async Task ReusesRuntimeForDifferentPromptsUntilExplicitUnload()
    {
        string model = Environment.GetEnvironmentVariable("SF_TAGGER_MODEL")!;
        string[] files = [Path.Combine(Environment.GetEnvironmentVariable("SF_TAGGER_SAMPLES")!, "chelsea.png")];
        await using var engine = new SiglipEngine();
        Task<Batch> Analyze(string labels) => engine.AnalyzeAsync(
            new Options(model, Options.ParseLabels(labels), 0, 1), files, _ => { }, default, "cpu");
        var first = await Analyze("Cat, Dog");
        Assert.Equal("cpu", first.Device);
        Assert.Equal("Cat", first.Images[0].Matches[0].Label.Name);
        var again = await Analyze("Dog, Pets=Cat");
        Assert.Equal("Pets", again.Images[0].Matches[0].Label.Name);
        Assert.Equal(1, engine.LoadCount);
        await engine.UnloadAsync(default);
        await Analyze("Dog, Cat");
        Assert.Equal(2, engine.LoadCount);
    }
}
