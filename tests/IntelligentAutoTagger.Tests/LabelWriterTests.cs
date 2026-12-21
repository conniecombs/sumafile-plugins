using System.Security.Cryptography;
using SimpleFile.PluginSdk;
using Xunit;

namespace SumaFile.IntelligentAutoTagger.Tests;

public sealed class LabelWriterTests
{
    private sealed class Capture : IPluginLabels
    {
        internal List<PluginLabelAddition[]> Requests { get; } = [];
        public Task<PluginLabel[]> ListLabelsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<int> AddLabelsAsync(PluginLabelAddition[] additions, CancellationToken ct)
        {
            Requests.Add(additions);
            return Task.FromResult(additions.Length);
        }
    }

    [Fact]
    public async Task SubmitsOnlyReviewedPairsOnceAndRejectsChangedPhotos()
    {
        var a = Path.GetTempFileName();
        var b = Path.GetTempFileName();
        try
        {
            var host = new Capture();
            var bird = new Match(new Candidate("Bird", "a bird", 2), 0.9);
            var snow = new Match(new Candidate("Snow", "snow", 7), 0.85);
            var other = new Match(new Candidate("Other", "other"), 0.8);
            byte[] bytes = [1, 2, 3];
            await File.WriteAllBytesAsync(a, bytes);
            await File.WriteAllBytesAsync(b, bytes);
            var first = new ImageResult(a, [bird, snow, other], [], SHA256.HashData(bytes), null);
            var second = first with { Path = b };
            Selection[] checks = [new(first, snow), new(second, bird), new(second, bird), new(second, snow)];
            Assert.Equal(0, await LabelWriter.AddAsync(host, [], default));
            Assert.Empty(host.Requests);
            Assert.Equal(2, await LabelWriter.AddAsync(host, checks, default));
            var request = Assert.Single(host.Requests);
            Assert.Equal([new PluginLabel(7, "Snow")], request[0].Labels);
            Assert.Equal([2L, 7L], request[1].Labels.Select(l => l.Id));
            Assert.Equal([a, b], request.Select(item => item.Path));
            await Assert.ThrowsAsync<InvalidDataException>(() => LabelWriter.AddAsync(host, [new(first, other)], default));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                LabelWriter.AddAsync(host, checks, new CancellationToken(true)));
            await File.WriteAllBytesAsync(b, [7, 8, 9]);
            await Assert.ThrowsAsync<InvalidDataException>(() => LabelWriter.AddAsync(host, checks, default));
            Assert.Single(host.Requests);
        }
        finally { File.Delete(a); File.Delete(b); }
    }
}
