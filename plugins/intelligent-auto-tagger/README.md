# Intelligent Auto-Tagger

Select local images and choose **Suggest image labels**. The plugin runs [SigLIP 2](https://huggingface.co/google/siglip2-base-patch16-224) on CPU by default and displays one thumbnail and up to five ranked suggestions per image. Choose your own vocabulary in Settings. The [research and comparison](RESEARCH.md) covers performance, alternatives, privacy, score calibration and release choices.

## Installation

Intelligent Auto-Tagger (`com.sumafile.intelligentautotagger`) requires a SumaFile host supporting SDK 1.2.0. It ships as an optional package in the offline marketplace. With `IPluginLabels` available, review the matches and choose **Add checked** to add existing labels. Other assignments stay intact. Each changed group has one Undo. Use the host revision in [sdk.lock.json](../../sdk.lock.json) or its matching release candidate. The earlier 1.2 preview predates folder authorization.

## First use

1. Use Windows x64 with a Windows ML runtime that supports the pinned ONNX export. Tests ran on Windows build 26300. Older Windows versions need separate verification.
2. In **Settings → Plugins**, install **Intelligent Auto-Tagger** from the offline marketplace or use **Install from file** with `SumaFile.IntelligentAutoTagger.sfplugin`. Review the requested access and enable the plugin only if you trust it. The host’s permission display is advisory.
3. Set **SigLIP 2 folder** to a local folder containing verified `model_quantized.onnx` and `tokenizer.json`. Run **Manage image tagging models** in the command palette to verify a folder, switch packs, download a pack or unload the session. The PowerShell helper below is an alternative. One pack is sufficient.
4. Edit **Photo labels**. For example, enter `Birds=a bird, Cars=a car, Beach, Sunset`. A name before `=` maps to an existing SumaFile label. A term after it describes what to match visually. Without `=` the label name itself is the term. Names are unique ignoring case. Commas delimit entries. The implementation reserves `=` and angle brackets. Use up to 40 entries, 72 characters per field and 64 tokens per complete prompt.
5. Use SumaFile’s **Manage labels** to define the names you want to apply. A fresh profile has organizational labels like Important. Only an unambiguous match to an existing label can be checked. Host IDs and colors stay intact.
6. Select 1–32 files and run the command from the context menu or command palette. Review the results. All boxes start unchecked. Escape or Cancel makes no edits. The Transfers window offers cancellation between operations. After a write is submitted, SumaFile waits for its outcome.
7. Confirm any additions in the Labels column. Retry with a fresh review if a file, label or selection changed.

The initial score floor is 1 in thousandths (0.001) and the display limit is 3. Set the floor to 0 to inspect rankings for weak matches. A score is not a calibrated probability. The model can suggest an unrelated concept and can miss a visible one. Review mode starts unchecked. Automatic commands are separate and disabled by default.

**Input limits.** JPEG, PNG, BMP and single-page TIFF, up to 64 MiB and 60 megapixels per file, maximum aspect ratio 16:1. The plugin skips unsupported, unreadable and multi-frame inputs reported by the decoder. It rejects UNC, mapped network drives, links and offline placeholders. Cloud synchronization products can expose fully local files as normal files. Reading a conventional file from a synced folder does not disable the sync client. Images are opened read-only. The preview shows the square model input after EXIF orientation, sRGB conversion and compositing transparency over white. RAW, HEIC, videos and background monitoring are outside this build.

## Choose a vocabulary

- **configured** uses up to 40 categories, with up to five terms per category and 80 terms total. `Pets=cat|dog, Beach, Cars=a car|automobile` uses the best term score for each category. Repeating a synonym never adds votes.
- **library** uses existing eligible SumaFile label names as prompts. An ambiguous name cannot be written. Choose **configured** if the library exceeds 40 categories or contains organizational names that are hard to identify visually.
- **both** keeps your configured aliases and includes remaining library labels within the same limits. A name without a library match remains available for review only. The plugin never creates labels.

## Folder and automatic commands

Open a local directory and run **Review labels for this folder** in the command palette. The host confirms the folder and whether to include subfolders. Process up to 32 images at a time. **Add checked** commits one reviewed group. **Skip group** advances without writing. **Pause** or Cancel in Transfers stops at a group boundary. The current group is retried when necessary. A native evaluation can finish before cancellation takes effect.

Reopen that folder and run **Resume tagging this folder**. Approval is renewed on every run. The plugin stores a checkpoint per folder in its SumaFile settings, including the next index, mode, counts and a digest of the sorted file paths, sizes, timestamps, model and configuration. There are no thumbnails or file lists in the checkpoint. A changed inventory, label vocabulary or configuration requires a fresh run. Previously applied labels are preserved. Starting again asks before replacing a checkpoint. An interrupted repeat of a committed group is safe because already-present labels do not produce a new edit.

### Automatic labels per photo

In **Settings → Plugins → Intelligent Auto-Tagger**, turn on **Enable automatic tagging commands**. The default is off. Choose **Maximum automatic labels per photo** and **Minimum automatic score in thousandths**. Run **Auto-tag selected images** or **Auto-tag this folder** and approve the scope. No command watches for new files.

| Maximum | How the plugin decides |
| --- | --- |
| **1** (default) | The highest score must match a unique library label, meet the minimum score and beat the runner-up by the configured lead. The default lead is 10 (0.010). Ties are skipped. |
| **2–5** | Each matching library label must independently meet the minimum score. Strongest matches come first. Equal scores are ordered by label name. The lead setting has no effect. The plugin can add fewer labels than the maximum, including none. |

The score setting accepts 1–1000. Enter 10 for 0.010 (the default) or 5 for 0.005. Lower values admit weaker matches. These are model scores, not percentages. Test a small selection before using a folder. Review settings are independent.

For example, create **Cat**, **Dog** and **Pets** in **Manage labels**, set **Photo labels** to `Cat, Dog, Pets=cat|dog` and choose a maximum of **2**. A qualifying cat photo gets **Cat** and **Pets**. Synonyms count once. Only unambiguous existing labels qualify. Existing assignments are preserved, including those outside the candidate list. A qualifying label already on the photo still counts toward the cap, so rerunning the same predictions will not add weaker labels. The cap never removes prior assignments.

Use **Undo** once per changed group. Changing the automatic maximum or score requires starting a fresh automatic folder run.

## Get a model

Use **Manage image tagging models** to select an existing pack offline or download the 224 or 384 pack. Download displays the source and size and asks for confirmation. The network path fetches only the pinned ONNX and tokenizer files from Hugging Face. A staging folder is promoted after verification. Existing packs are checked and never overwritten. Cancel via Transfers. Weights stay outside the app and installer.

For the script option, run from the repository root using PowerShell 7.2 or newer. The default 224 pack needs about 412 MB. Choose a new destination. The helper checks sizes and SHA-256 against [models.json](models.json). Change `224` to `384` and use a separate folder to try the other model.

```powershell
$models = Join-Path $env:LOCALAPPDATA 'SumaFileModels'
.\scripts\Get-AutoTaggerModel.ps1 -Resolution 224 -Destination "$models\SigLIP2-224"
```

For offline setup, point the plugin at an existing local pack or use this command instead of downloading to verify and copy an existing pack into a fresh folder.

```powershell
$models = Join-Path $env:LOCALAPPDATA 'SumaFileModels'
.\scripts\Get-AutoTaggerModel.ps1 -Resolution 224 -FromFolder 'D:\Models\SigLIP2-224' -Destination "$models\SigLIP2-224"
```

Every fresh session verifies both files. The plugin keeps one session in memory through repeated groups and commands. It releases it after five idle minutes, on a switch, on unload or when disabled. **directx** requests a DirectX session with CPU fallback. Individual operations may still run on CPU. The review shows which session was used. A different export with the same dimensions or file name will fail verification. To change versions, review the model, tokenizer, preprocessing and license together and update the embedded pins. Do not store weights in the plugin’s installation folder, which can be replaced during upgrades.

## Build and test

For a repeatable 512-image evaluation of accuracy and throughput, follow the [photo benchmark](BENCHMARK.md).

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
- `ModelManager.cs` and `ModelPacks.cs` handle pack selection and verification. `Siglip.cs` caches a serialized session and evaluates up to four images together. `PhotoQueue.cs` tracks folder checkpoints and the automatic selection policy. `Suggestions.cs` handles settings, ranking and name-to-ID binding.
- `Review.cs` presents the WinUI dialog through the host. `LabelWriter.cs` rechecks image hashes, keeps files open while applying and submits a single additive request.
- [Tests](../../tests/IntelligentAutoTagger.Tests) cover settings, ranking, path restrictions, model rejection, reference tokens, real inference and reviewed writes. No application database, external script runner or inference server is linked into the plugin.
