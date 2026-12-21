# Intelligent Auto-Tagger

Select local images and choose **Suggest image labels**. The plugin runs [SigLIP 2](https://huggingface.co/google/siglip2-base-patch16-224) on the CPU and displays one thumbnail and up to five ranked suggestions per image. Choose your own vocabulary in Settings. The [research and comparison](RESEARCH.md) covers performance, alternatives, privacy, score calibration and release choices.

## Installation

Intelligent Auto-Tagger (`com.sumafile.intelligentautotagger`) requires a SumaFile host supporting SDK 1.2.0. It ships as an optional package in the offline marketplace. With `IPluginLabels` available, review the matches and choose **Add checked** to add existing labels. Other assignments stay intact. One Undo restores the batch. Workspaces without this capability can only display suggestions.

## First use

1. Use Windows x64 with a Windows ML runtime that supports the pinned ONNX export. Tests ran on Windows build 26300. Older Windows versions need separate verification.
2. In **Settings → Plugins**, install **Intelligent Auto-Tagger** from the offline marketplace or use **Install from file** with `SumaFile.IntelligentAutoTagger.sfplugin`. Review the requested access and enable the plugin only if you trust it. The host’s permission display is advisory.
3. Set **SigLIP 2 folder** to a local folder containing verified `model_quantized.onnx` and `tokenizer.json`. Use the helper below for a new folder. One pack is sufficient.
4. Edit **Photo labels**. For example, enter `Birds=a bird, Cars=a car, Beach, Sunset`. A name before `=` maps to an existing SumaFile label. A term after it describes what to match visually. Without `=` the label name itself is the term. Names are unique ignoring case. Commas delimit entries. The implementation reserves `=` and angle brackets. Use up to 40 entries, 72 characters per field and 64 tokens per complete prompt.
5. Use SumaFile’s **Manage labels** to define the names you want to apply. A fresh profile has organizational labels like Important. Only an unambiguous match to an existing label can be checked. Host IDs and colors stay intact.
6. Select 1–32 files and run the command from the context menu or command palette. Review the results. All boxes start unchecked. Escape or Cancel makes no edits. The Transfers window offers cancellation between operations. After a write is submitted, SumaFile waits for its outcome.
7. Confirm any additions in the Labels column. Retry with a fresh review if a file, label or selection changed.

The initial score floor is 1 in thousandths (0.001) and the display limit is 3. Set the floor to 0 to inspect rankings for weak matches. A score is not a calibrated probability. The model can suggest an unrelated concept and can miss a visible one. No label is added without an explicit check and confirmation.

**Input limits.** JPEG, PNG, BMP and single-page TIFF, up to 64 MiB and 60 megapixels per file, maximum aspect ratio 16:1. The plugin skips unsupported, unreadable and multi-frame inputs reported by the decoder. It rejects UNC, mapped network drives, links and offline placeholders. Cloud synchronization products can expose fully local files as normal files. Reading a conventional file from a synced folder does not disable the sync client. Images are opened read-only. The preview shows the square model input after EXIF orientation, sRGB conversion and compositing transparency over white. RAW, HEIC, videos, recursive folder tagging and background monitoring are outside this build.

## Get a model

Run from the repository root using PowerShell 7.2 or newer. The default 224 pack needs about 412 MB. Choose a new destination. The helper checks sizes and SHA-256 against [models.json](models.json). Change `224` to `384` and use a separate folder to try the other model.

```powershell
$models = Join-Path $env:LOCALAPPDATA 'SumaFileModels'
.\scripts\Get-AutoTaggerModel.ps1 -Resolution 224 -Destination "$models\SigLIP2-224"
```

For offline setup, point the plugin at an existing local pack or use this command instead of downloading to verify and copy an existing pack into a fresh folder.

```powershell
$models = Join-Path $env:LOCALAPPDATA 'SumaFileModels'
.\scripts\Get-AutoTaggerModel.ps1 -Resolution 224 -FromFolder 'D:\Models\SigLIP2-224' -Destination "$models\SigLIP2-224"
```

The plugin verifies both files at the start of each command. A different export with the same dimensions or file name will fail verification. To change versions, review the model, tokenizer, preprocessing and license together and update the embedded pins. Do not store weights in the plugin’s installation folder, which can be replaced during upgrades.

## Build and test

Use the same Windows x64 .NET 10 SDK and NuGet environment as the [plugins repository](https://github.com/conniecombs/sumafile-plugins). The plugin requires its packed SDK under `.sdk\packages`. A fresh checkout can bootstrap this with `node scripts/build.mjs --sdk-only`. For a local SDK source use the repo’s `--sdk-source` option. Run the following from the repository root.

```powershell
$work = Join-Path $env:TEMP 'sumafile-tagger-trial'
.\scripts\Build-AutoTagger.ps1 -WorkRoot $work
```

The helper copies the relevant inputs to a fresh subdirectory of `-WorkRoot`, restores locked dependencies, runs Release tests and checks that exactly the manifest, plugin DLL and dependency JSON match their package entries. The last line gives the path to the validated `.sfplugin`. Use `-RefreshLocks` only when deliberately refreshing checked-in dependency locks.

For real-model tests, set the following environment variables before invoking the build. The optional helper downloads six public test images and verifies their hashes. Without assets the asset-dependent tests report skips. The tests never download anything themselves.

```powershell
$env:SF_TAGGER_MODEL = "$models\SigLIP2-224"
$env:SF_TAGGER_SAMPLES = .\scripts\Get-AutoTaggerSamples.ps1 -Destination "$work\photos"
.\scripts\Build-AutoTagger.ps1 -WorkRoot $work
```

The [full solution build](../../README.md#build-on-windows) runs these tests with `--test` and includes `set/marketplace/SumaFile.IntelligentAutoTagger.sfplugin` in the curated set. The model files and test images are excluded.

## Code map

- `Plugin.cs` owns command routing, cancellation and the optional host capability.
- `LocalImage.cs` validates and decodes selected files. `SiglipTokenizer.cs` implements the pinned text tokenizer in managed code.
- `Siglip.cs` checks model files, constructs one CPU session per command and evaluates up to four images together. `Suggestions.cs` handles settings, ranking and name-to-ID binding.
- `Review.cs` presents the WinUI dialog through the host. `LabelWriter.cs` rechecks image hashes, keeps files open while applying and submits a single additive request.
- [Tests](../../tests/IntelligentAutoTagger.Tests) cover settings, ranking, path restrictions, model rejection, reference tokens, real inference and reviewed writes. No application database, external script runner or inference server is linked into the plugin.
