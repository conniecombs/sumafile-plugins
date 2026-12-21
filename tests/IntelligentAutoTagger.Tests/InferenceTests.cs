using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace SumaFile.IntelligentAutoTagger.Tests;

public sealed class InferenceTests(ITestOutputHelper output)
{
    private static string Model => Environment.GetEnvironmentVariable("SF_TAGGER_MODEL") ?? "";
    private static string Samples => Environment.GetEnvironmentVariable("SF_TAGGER_SAMPLES") ?? "";

    public sealed class SampleFactAttribute : FactAttribute
    {
        public SampleFactAttribute()
        {
            if (Model.Length == 0 || Samples.Length == 0) Skip = "Set SF_TAGGER_MODEL and SF_TAGGER_SAMPLES for the Windows ML smoke test.";
        }
    }

    [SampleFact]
    public async Task ScorePublicSamples()
    {
        string[] files = ["chelsea.png", "dog.jpg", "coffee.png", "astronaut.png", "rocket.jpg", "camera.png"];
        var paths = files.Select(name => Path.Combine(Samples, name)).ToArray();
        var labels = Options.ParseLabels("Cat, Dog, Bird, Flower, Beach, Mountain, Forest, Sunset, Car, Building, Food, Coffee, Portrait, Snow, Boat, Bicycle, Astronaut, Rocket, Camera, Photographer");
        var options = new Options(Model, labels, 0, 3);
        var timings = new List<long>();
        var timer = Stopwatch.StartNew();
        var batch = await Siglip.AnalyzeAsync(options, paths, _ => timings.Add(timer.ElapsedMilliseconds), default);
        timer.Stop();
        output.WriteLine($"{batch.Model} total {timer.ElapsedMilliseconds} ms, cumulative {string.Join(", ", timings)}");
        Assert.Equal(paths, batch.Images.Select(image => image.Path));
        Assert.Equal(2, timings.Count);
        foreach (var image in batch.Images)
        {
            Assert.Null(image.Error);
            int side = batch.Model.EndsWith("384", StringComparison.Ordinal) ? 384 : 224;
            Assert.Equal(side * side * 4, image.Pixels!.Length);
            Assert.Equal(32, image.Digest!.Length);
            Assert.NotEmpty(image.Matches);
            output.WriteLine($"{Path.GetFileName(image.Path)}  " + string.Join("  ", image.Matches.Select(m => $"{m.Label.Name} {m.Similarity:F4}")));
        }
        Assert.Equal("Cat", batch.Images[0].Matches[0].Label.Name);
        Assert.Equal("Dog", batch.Images[1].Matches[0].Label.Name);
        Assert.Equal("Coffee", batch.Images[2].Matches[0].Label.Name);
        Assert.All(batch.Images.Take(3), image => Assert.True(image.Matches[0].Similarity >= 0.001));
    }

    [SampleFact]
    public async Task BadImageDoesNotPoisonBatch()
    {
        var options = new Options(Model, Options.ParseLabels("Cat, Dog"), 1, 2);
        var batch = await Siglip.AnalyzeAsync(options,
            [Path.Combine(Model, "tokenizer.json"), Path.Combine(Samples, "missing.jpg"), Path.Combine(Samples, "dog.jpg")],
            _ => { }, default);
        Assert.NotNull(batch.Images[0].Error);
        Assert.NotNull(batch.Images[1].Error);
        Assert.Null(batch.Images[2].Error);
        Assert.Equal("Dog", batch.Images[2].Matches[0].Label.Name);
    }
}
