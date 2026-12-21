# Local photo benchmark

The optional benchmark runs the installed Windows ML runtime through the plugin's own decoder, tokenizer, session cache, scorer and automatic label selector. It never opens a user library, writes SumaFile labels, uploads results or downloads assets during tests. The corpus, reports and model stay outside the plugin package.

## Prepare the data

Use PowerShell 7.2 or newer on Windows x64. Start in the `sumafile-plugins` checkout with the matching SDK bootstrapped and a verified SigLIP 2 pack. Set `$work` to a local scratch folder and `$model` to the pack directory.

```powershell
$photos = .\scripts\Get-AutoTaggerBenchmark.ps1 -Destination "$work\coco-512"
```

This explicit download fetches about 104 MB. To reuse an existing copy without network access, pass `-LocalSource` pointing to its folder of JPEGs and annotations. Choose a fresh destination. The script pins the annotation revision and verifies both the annotation digest and a SHA-256 fingerprint of the 512 filenames and image hashes.

The [COCO 2017 validation split](https://cocodataset.org/#download) contains natural scenes with multiple annotated objects. The script reads [the instance annotations mirrored on Hugging Face](https://huggingface.co/datasets/pcuenq/coco2017-instances/blob/0d2b1478a7c692d6227612841b28512da3def874/instances_val2017.json), sorts the 5,000 filenames by the SHA-256 of their ASCII bytes and downloads the first 512 JPEGs from COCO's S3 bucket. Selection never uses labels or predictions. Keep the accompanying annotation file for the original image links and licenses. See the [COCO terms](https://cocodataset.org/#termsofuse) and [dataset paper](https://arxiv.org/abs/1405.0312). Do not commit the images.

## Run on an idle machine

Run the benchmark separately from the regular suite. A fresh process for each request keeps the two peak memory measurements independent. Use a fresh report filename for each run.

```powershell
$tests = 'tests\IntelligentAutoTagger.Tests\IntelligentAutoTagger.Tests.csproj'
dotnet restore $tests --locked-mode
if ($LASTEXITCODE) { throw 'Restore failed.' }
dotnet build $tests -c Release --no-restore
if ($LASTEXITCODE) { throw 'Build failed.' }
$env:SF_TAGGER_BENCHMARK = $photos
$env:SF_TAGGER_MODEL = $model
try {
    foreach ($device in 'cpu','directx') {
        $env:SF_TAGGER_DEVICE = $device
        $env:SF_TAGGER_REPORT = "$work\coco-512-$device.json"
        dotnet test $tests -c Release --no-build --filter 'FullyQualifiedName~BenchmarkTests.MeasurePhotoLabels'
        if ($LASTEXITCODE) { throw "Benchmark failed for $device." }
    }
} finally {
    Remove-Item Env:SF_TAGGER_BENCHMARK,Env:SF_TAGGER_DEVICE,Env:SF_TAGGER_REPORT -ErrorAction SilentlyContinue
}
```

## Read the report

- Both device requests score the same first eight filenames in ordinal order. A fresh session includes verification and model loading. Three more passes reuse that session. The report gives all four times, the warm median, selected backend, predictions, model load count and peak working set of the test process. `cpu-fallback` means the requested DirectX path fell back. Even a DirectX session may execute some operations on the CPU. No hardware speedup is assumed.
- Each device request then measures throughput over all 512 photos in groups of 32, including image reads, hashing, decoding, prompt encoding and ranking. Timings exclude dataset preparation, report generation, SumaFile's dialogs and database writes. Peak working set covers the entire process including annotation parsing. It does not measure dedicated GPU memory.
- The sixteen candidate labels are cat, dog, bird, bicycle, boat, car, person, bus, train, airplane, horse, elephant, umbrella, laptop, chair and pizza. Each maps to a distinct label ID. Six also occur in the default vocabulary. The remaining labels provide unambiguous COCO categories in place of concepts like “sunset” without COCO object annotations.
- Each object class counts once per photo, including small, partially visible and crowd instances. Photos with no matching class are negatives. `topOneOnEligible` is the fraction of positive photos whose highest-ranked label occurs in the annotations, before any threshold. All threshold metrics include the negatives.
- Review counts up to three displayed suggestions as predictions before a human decides. The default automatic sweep uses a single winner, a minimum lead of 0.010 and the indicated score floor. The separate `multiLabelSweeps` use the same selector with caps of 2–5 and per-label floors of 0.001, 0.003, 0.005, 0.010 and 0.020. In these runs there is no lead requirement. `imagesWithMultiple` counts photos with at least two qualifying labels. The report preserves the five highest scores for each photo. Compare the default 0.001 review and 0.010 automatic settings against neighboring cutoffs. Scores are model-specific, not probabilities of correctness.
- Each sweep includes image coverage, exact label-set matches, photos with any false positives, per-label counts and micro-averaged metrics across 8,192 photo-label decisions. Precision divides correct suggestions by all suggestions. Recall divides recovered labels by all known labels. False-positive rate divides incorrect suggestions by all known negatives. Undefined ratios are null.
- COCO annotations can omit visible objects. This check measures agreement on a fixed public object vocabulary. Personal tags, other concepts, other models and different libraries can produce very different results. Keep review enabled until the intended library has been evaluated.

## Selecting a starting threshold

In the local 512-photo CPU trial, a score floor of 0.100 with a lead of 0.010
produced one automatic match at 224 and two at 384. Lowering only the floor to
0.010 produced 69 correct matches out of 73 additions at 224 and 69 out of 71
at 384. The latter settings are the initial opt-in policy. They leave most
photos untouched. At the review floor of 0.001, 177 of 244 suggestions agreed
with annotations at 224 and 189 of 249 at 384. These measurements guided the
defaults on this subset. They do not estimate performance on an independent
holdout or a personal library. Keep automatic mode off until you have reviewed
a sample with your own vocabulary.
