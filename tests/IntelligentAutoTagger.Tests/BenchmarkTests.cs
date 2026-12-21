using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace SumaFile.IntelligentAutoTagger.Tests;

// Opt-in, run by itself to avoid measuring the test suite's other inferences.
public sealed class BenchmarkTests(ITestOutputHelper output)
{
    private const string DataHash = "7B5AA17ED680CF801AF7E29EB8BC9AC2012CE6986E9BF66EAE62AA7358CA203C";
    private const string AnnotationHash = "E8C7F7908F1D7278341FAE127D0DA654F102F11BD7B21D8AEEFA635B8C810B6F";
    private const string Vocabulary = "cat,dog,bird,bicycle,boat,car,person,bus,train,airplane,horse,elephant,umbrella,laptop,chair,pizza";
    private static readonly string[] Names = Vocabulary.Split(',');
    private static string Setting(string key) => Environment.GetEnvironmentVariable("SF_TAGGER_" + key) ?? "";

    public sealed class BenchmarkFactAttribute : FactAttribute
    {
        public BenchmarkFactAttribute()
        {
            if (Setting("BENCHMARK").Length == 0) Skip = "Opt in with SF_TAGGER_BENCHMARK. See BENCHMARK.md.";
        }
    }

    private sealed record Example(string Path, string[] Truth);
    private sealed record Row(string[] Truth, string[] Predicted);
    private sealed record Counts(int TruePositive, int FalsePositive, int FalseNegative, int TrueNegative)
    {
        private static double? Ratio(int numerator, int denominator) => denominator == 0 ? null : (double)numerator / denominator;
        public double? Precision => Ratio(TruePositive, TruePositive + FalsePositive);
        public double? Recall => Ratio(TruePositive, TruePositive + FalseNegative);
        public double? FalsePositiveRate => Ratio(FalsePositive, FalsePositive + TrueNegative);
        public double? F1 => Ratio(2 * TruePositive, 2 * TruePositive + FalsePositive + FalseNegative);
    }

    private static Counts Count(Row[] rows, string? category = null)
    {
        int tp = 0, fp = 0, fn = 0, tn = 0;
        foreach (var row in rows)
        foreach (var label in Names)
        {
            if (category != null && label != category) continue;
            if (row.Predicted.Contains(label))
            {
                if (row.Truth.Contains(label)) tp++; else fp++;
            }
            else if (row.Truth.Contains(label)) fn++;
            else tn++;
        }
        return new Counts(tp, fp, fn, tn);
    }

    [Fact]
    public void CountsMultipleLabelsAbstentionsAndNegativeImages()
    {
        Row[] rows = [new(["cat", "dog"], ["cat", "bird"]), new(["dog"], []), new([], ["cat"]), new([], [])];
        var all = Count(rows);
        Assert.Equal(new Counts(1, 2, 2, 4 * Names.Length - 5), all);
        Assert.Equal(1d / 3, all.Precision);
        Assert.Equal(1d / 3, all.Recall);
        Assert.Equal(new Counts(1, 1, 0, 2), Count(rows, "cat"));
        Assert.Null(Count(rows, "pizza").Precision);
        Assert.Null(Count(rows, "pizza").Recall);
    }

    private static Example[] LoadExamples(string folder)
    {
        string[] files = Directory.GetFiles(folder, "*.jpg").Order(StringComparer.Ordinal).ToArray();
        if (files.Length != 512) throw new InvalidDataException("Expected 512 public COCO photos.");
        var lines = files.Select(file =>
        {
            using var stream = File.OpenRead(file);
            return $"{Path.GetFileName(file)} {Convert.ToHexString(SHA256.HashData(stream))}";
        });
        Assert.Equal(DataHash, Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join("\n", lines)))));
        var bytes = File.ReadAllBytes(Path.Combine(folder, "instances_val2017.json"));
        Assert.Equal(AnnotationHash, Convert.ToHexString(SHA256.HashData(bytes)));
        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        var categories = root.GetProperty("categories").EnumerateArray()
            .ToDictionary(x => x.GetProperty("id").GetInt32(), x => x.GetProperty("name").GetString()!);
        var truth = root.GetProperty("annotations").EnumerateArray().ToLookup(x => x.GetProperty("image_id").GetInt32(),
            x => categories[x.GetProperty("category_id").GetInt32()]);
        var ids = root.GetProperty("images").EnumerateArray()
            .ToDictionary(x => x.GetProperty("file_name").GetString()!, x => x.GetProperty("id").GetInt32());
        return files.Select(file => new Example(file, Names.Intersect(truth[ids[Path.GetFileName(file)]]).ToArray())).ToArray();
    }

    private static object Evaluate(Options options, Example[] examples, Batch batch, int floor, bool automatic)
    {
        var scores = options with { AutoFloor = floor, AllowAutomatic = automatic };
        var selected = automatic ? AutomaticLabels.Select(AutomaticLabels.Scoring(scores), batch)
            .ToLookup(s => s.Image.Path, s => s.Match.Label.Name) : null;
        var rows = examples.Zip(batch.Images, (example, image) =>
            new Row(example.Truth, selected == null
                ? image.Matches.Where(m => m.Similarity >= floor / 1000d).Take(3).Select(m => m.Label.Name).ToArray()
                : selected[image.Path].ToArray())).ToArray();
        return new
        {
            mode = automatic ? "auto" : "review",
            floor = floor / 1000d,
            limit = automatic ? options.AutoLimit : 3,
            lead = automatic && options.AutoLimit == 1 ? options.Margin / 1000d : 0,
            imagesWithMultiple = rows.Count(row => row.Predicted.Length > 1),
            imagesWithPredictions = rows.Count(row => row.Predicted.Length != 0),
            imagesWithFalsePositives = rows.Count(row => row.Predicted.Except(row.Truth).Any()),
            exactMatches = rows.Count(row => row.Truth.ToHashSet().SetEquals(row.Predicted)),
            micro = Count(rows),
            categories = Names.ToDictionary(name => name, name => Count(rows, name))
        };
    }

    [BenchmarkFact]
    public async Task MeasurePhotoLabels()
    {
        string folder = Setting("BENCHMARK"), report = Setting("REPORT");
        string device = Setting("DEVICE") == "" ? "cpu" : Setting("DEVICE");
        if (device is not ("cpu" or "directx") || !Path.IsPathFullyQualified(report) || !Path.IsPathFullyQualified(Setting("MODEL")))
            throw new InvalidDataException("Supply an absolute report filename, model directory and cpu or directx.");
        if (File.Exists(report)) throw new InvalidOperationException("Use a fresh report file.");
        var examples = LoadExamples(folder);
        var options = new Options(Setting("MODEL"), Options.ParseLabels(Vocabulary), 0, Options.MaxLabels)
            .Bind(Names.Select((name, index) => ((long)index + 1, name)));
        await using var engine = new SiglipEngine();
        using var process = Process.GetCurrentProcess();
        var timings = new List<double>();
        var actualDevices = new HashSet<string>();
        async Task<Batch> Run(Example[] data)
        {
            var files = data.Select(x => x.Path).ToArray();
            var watch = Stopwatch.StartNew();
            var batch = await engine.AnalyzeAsync(options, files, _ => { }, default, device);
            timings.Add(watch.Elapsed.TotalMilliseconds);
            actualDevices.Add(batch.Device);
            Assert.Equal(files, batch.Images.Select(image => image.Path));
            foreach (var photo in batch.Images)
            {
                Assert.Null(photo.Error);
                Assert.NotEmpty(photo.Matches);
            }
            return batch;
        }

        // Compare both device requests on the same eight images with one fresh and three reused-session passes.
        var probe = examples[..8];
        Batch sample = await Run(probe);
        for (int i = 0; i < 3; i++) sample = await Run(probe);
        var probeTimes = timings.ToArray();
        timings.Clear();
        var images = new List<ImageResult>();
        foreach (var part in examples.Chunk(Options.MaxFiles))
        {
            var chunk = await Run(part);
            images.AddRange(chunk.Images.Select(image => image with { Pixels = null, Digest = null }));
        }
        var full = new Batch(sample.Model, [.. images]);
        var eligible = examples.Count(example => example.Truth.Length > 0);
        var topOne = images.Zip(examples).Count(pair => pair.Second.Truth.Contains(pair.First.Matches[0].Label.Name));
        var sweeps = new List<object>();
        foreach (int floor in new[] { 0, 1, 5, 10, 50, 100 })
            sweeps.Add(Evaluate(options, examples, full, floor, false));
        foreach (int floor in new[] { 10, 20, 25, 30, 50, 100, 200, 500 })
            sweeps.Add(Evaluate(options, examples, full, floor, true));
        var multiLabelSweeps = new List<object>();
        foreach (int cap in new[] { 2, 3, 4, 5 })
        foreach (int floor in new[] { 1, 3, 5, 10, 20 })
            multiLabelSweeps.Add(Evaluate(options with { AutoLimit = cap }, examples, full, floor, true));
        process.Refresh();
        var summary = new
        {
            dataset = "COCO val2017", DataHash, AnnotationHash, labels = Names,
            model = sample.Model, requested = device, actualDevices, engine.LoadCount,
            processPeakMiB = process.PeakWorkingSet64 / 1048576d,
            probeSize = probe.Length, coldMs = probeTimes[0], warmMs = probeTimes[1..],
            warmMedianMs = probeTimes[1..].Order().ElementAt(1),
            probePredictions = sample.Images.Select(i => new { file = Path.GetFileName(i.Path),
                best = i.Matches[0].Label.Name, score = i.Matches[0].Similarity }),
            scored = images.Count, eligible, multiple = examples.Count(e => e.Truth.Length > 1),
            topOneOnEligible = (double)topOne / eligible,
            chunkMs = timings, elapsedSeconds = timings.Sum() / 1000,
            imagesPerSecond = 1000 * images.Count / timings.Sum(),
            sweeps, multiLabelSweeps,
            predictions = images.Zip(examples).Select(pair => new { file = Path.GetFileName(pair.First.Path),
                truth = pair.Second.Truth, matches = pair.First.Matches.Take(5).Select(m => new { m.Label.Name, m.Similarity }) })
        };
        await using var stream = new FileStream(report, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await JsonSerializer.SerializeAsync(stream, summary, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
        output.WriteLine($"{sample.Model}, {images.Count} images, {engine.LoadCount} model load(s). Report saved to {report}.");
        Assert.Equal(1, engine.LoadCount);
    }
}
