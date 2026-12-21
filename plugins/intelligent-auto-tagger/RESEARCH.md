# Choosing a local photo tagger for SumaFile

> This is the original scaffold comparison. See the [current usage guide](README.md) for the implemented model manager, DirectX option, folder permissions and automatic mode.

**Start with SigLIP 2 Base at 224 pixels, a 378.0 MB quantized model.** The tokenizer brings the whole pack to 412.4 MB. Use the 384-pixel version when fine detail matters enough to justify more CPU time. Keep the command opt-in, let people review each match, and give one Undo for the entire batch.

The optional plugin uses SDK 1.2 to review suggestions and save only checked labels. When the workspace does not expose `IPluginLabels`, it displays suggestions without offering edits.

## What “intelligent” means here

Suppose SumaFile already has labels named Birds, Beach, Sunset and To Do. Set the plugin’s photo labels to `Birds=a bird, Beach=a sandy beach, Sunset`. The model scores all three descriptions against every selected image. A single image can match all three or none. A checked Birds match uses the host’s existing ID, spelling and color. To Do survives untouched. A new label such as Puffins must be created in SumaFile first.

A score describes how closely a photo matches a prompt. It cannot establish ownership, identity, intent or the meaning of a private project code. “Wedding” may be visible. “Send to printer” generally needs a rule or a person. For personally meaningful collections, compare a small set of approved examples against future photos before considering retraining.

### Content filtering and privacy

The inference path contains no prompt denylist, NSFW classifier, remote moderation call or text-generation refusal step. It scores user-defined visual categories, including adult-content labels if entered. The shipped vocabulary contains everyday photo subjects. [Google describes training-data filtering and bias mitigation](https://arxiv.org/html/2502.14786v1). That history and the limited test set preclude a blanket “uncensored” or reliability claim. Adult-content identification was not evaluated. A missing match is especially weak evidence that a category is absent.

The setup helper can download two pinned public files or verify copies from an offline folder. At runtime the plugin reads only the chosen pack and selected local files, calls OS image and ML APIs, uses the host’s settings and label services, and makes no application network requests. It keeps no image index, embeddings, inference logs or sidecar files. Label settings and approved assignments remain in SumaFile. File names and thumbnails are visible during review. An OS-wide traffic audit was outside this test. Plugin permissions in the [host contract](https://github.com/conniecombs/SumaFile/blob/a3caf07d07e338bb77ed1e42cead744b2a39da12/docs/PLUGINS.md) are informational. In-process plugins must be trusted.

## Model choices within 350–500 MB

Numbers below use decimal MB for the specific graph or graph set. A model family’s parameter count is a poor guide to disk or RAM. Only the first two rows are implemented and tested. The remaining rows are alternatives that need different pins, adapters or dependencies.

| Choice | Model size | Why choose it | Costs and limits |
| --- | ---: | --- | --- |
| [SigLIP 2 Base/16 224, quantized](https://huggingface.co/onnx-community/siglip2-base-patch16-224-ONNX/tree/main/onnx) | 378.0 MB | Best starting point here. Multilingual image–text matching, independent scores, one CPU graph. | Small or distant objects may disappear at 224. Full-frame square resizing can distort panoramas. |
| [SigLIP 2 Base/16 384, quantized](https://huggingface.co/onnx-community/siglip2-base-patch16-384-ONNX/tree/main/onnx) | 379.2 MB | More image detail for 1.17 MB extra. Same tokenizer. Worth testing for wildlife and busy group scenes. | 576 image patches versus 196. Higher compute and working memory. Six easy photos showed no decisive ranking advantage. |
| [SigLIP 2 Base/16 256, quantized](https://huggingface.co/onnx-community/siglip2-base-patch16-256-ONNX/tree/main/onnx) | ~378 MB | Middle ground at 256 patches, same model family. | A third pack to certify and tune. Benchmark it only if 224 misses detail and 384 is too slow. |
| [SigLIP Base/16 384 FP16](https://huggingface.co/Xenova/siglip-base-patch16-384/tree/main/onnx) | ~408 MB | A useful comparison on hardware with efficient half-precision support. [Apache-2.0 model card](https://huggingface.co/google/siglip-base-patch16-384). | Older generation, different tokenizer, CPU/runtime support to verify. No assumed advantage over quantized SigLIP 2. |
| [CLIP ViT-L/14 quantized](https://huggingface.co/Xenova/clip-vit-large-patch14/blob/main/onnx/model_quantized.onnx) | ~432 MB | Well-known reference for English prompt experiments. | Requires CLIP preprocessing, tokenizer and independent score calibration. [OpenAI’s model card](https://huggingface.co/openai/clip-vit-large-patch14) lists deployment as outside its intended scope. Keep as a research comparator. |
| [SmolVLM 500M Instruct Q4](https://huggingface.co/HuggingFaceTB/SmolVLM-500M-Instruct/tree/main/onnx) | ~484.7 MB | Can propose new concepts and short captions when no taxonomy exists. [Model card](https://huggingface.co/HuggingFaceTB/SmolVLM-500M-Instruct). | Three graphs of about 229, 189 and 66.7 MB before tokenizer/runtime. Iterative decoding, more RAM, hallucinations, duplicate names and unreliable free-form output. Require explicit mapping to approved IDs. |
| [SigLIP 2 224 Q4F16](https://huggingface.co/onnx-community/siglip2-base-patch16-224-ONNX/tree/main/onnx) | 497.4 MB | Possible hardware-specific experiment. | Larger than the 8-bit export. With the 34.4 MB tokenizer this exceeds 500 MB. Operator support needs testing. |

The [SigLIP 2 paper, Table 1](https://arxiv.org/html/2502.14786v1) reports zero-shot ImageNet validation results of 78.2, 79.1 and 80.6 for the original Base models at 224, 256 and 384. These scores concern single-label classification. The local quantized exports and SumaFile’s multi-label use have separate evidence below.

**Other approaches.** A small [MobileNet classifier](https://huggingface.co/onnxmodelzoo/mobilenetv2-12-int8/tree/main) can map a dominant ImageNet class to a broad label. An [SSD object detector](https://huggingface.co/onnxmodelzoo/ssd_mobilenet_v1_12-int8/tree/main) can find several known objects and boxes. Both are far below the requested range and need fixed-vocabulary mapping. A [dedicated RAM++ tagger](https://huggingface.co/anakhiu/ram-plus-onnx-int8) supplies 4,585 outputs and thresholds, but that export alone is 873 MB. [MobileCLIP’s model terms](https://github.com/apple/ml-mobileclip/blob/main/LICENSE_MODELS) exclude product development. These are poor fits for this particular release.

## Evidence from this PC

Windows x64 build 26300, AMD Ryzen 9 9950X, Windows.AI.MachineLearning CPU device, .NET 10 Release. Each run loaded and hashed the model and tokenizer, built prompt tokens, opened and hashed six public images, decoded them with Windows Imaging Component, and scored 20 labels in batches of four and two. Times exclude application startup, UI, downloads and label persistence. Five runs per pack used fresh test processes with alternating order. System file caches were allowed to warm. Other processes could run concurrently.

| Pack | Total pack bytes | Six-image median | Range | Individual elapsed times in ms |
| --- | ---: | ---: | ---: | --- |
| 224 | 412,363,174 | 2.399 s | 2.059–2.444 s | 2399, 2443, 2444, 2134, 2059 |
| 384 | 413,530,534 | 2.997 s | 2.486–3.291 s | 3291, 2997, 3130, 2486, 2676 |

The 384 pack took about 25% longer at the median for this batch. Hashing, tokenizer construction and session startup are included once per invocation. Large libraries, cold disks, slower laptops and very high-resolution photos can behave differently. Peak RAM was not measured. A 412 MB pack is a download size, not a memory ceiling.

| Public example | Best match at 224 | Best match at 384 | What to check during review |
| --- | ---: | ---: | --- |
| Chelsea | Cat 0.0399 | Cat 0.0303 | Portrait may also appear. |
| Dog | Dog 0.0043 | Dog 0.0026 | A 0.01 cutoff would hide a correct answer. |
| Coffee cup | Coffee 0.0188 | Coffee 0.0333 | The broader Food label scored much lower. |
| Astronaut | Astronaut 0.0306 | Astronaut 0.0755 | Portrait can be a useful secondary label. |
| Rocket launch | Rocket 0.0246 | Rocket 0.0112 | Astronaut was also suggested despite no visible astronaut. |
| Photographer | Photographer 0.0485 | Photographer 0.0778 | Camera correctly ranked second on both. |

Test photos come from [scikit-image’s example collection](https://scikit-image.org/docs/stable/api/skimage.data.html) and [PyTorch Hub’s dog image](https://github.com/pytorch/hub/blob/master/images/dog.jpg). The benchmark uses the 16 default names plus Astronaut, Rocket, Camera and Photographer, with filtering disabled so weak results are visible. The subjects are deliberately clear and named in that list. This verifies the full inference path on these six cases. It gives no population accuracy estimate. For comparison, an earlier, out-of-range 24.3 MB [TinyCLIP](https://huggingface.co/onnx-community/TinyCLIP-ViT-8M-16-Text-3M-YFCC15M-ONNX/tree/main/onnx) trial put Cat above Dog. The scaffold accepts only the two SigLIP 2 packs.

## How to decide which labels to write

| Policy | Advantages | Drawbacks and decision |
| --- | --- | --- |
| Preview only | Fallback when a workspace lacks `IPluginLabels`. | Manual label picker for every edit. Included. |
| Review and add existing labels | Keeps spelling, color, search/filter behavior, user edits and one-step Undo. The user sees the actual input and picks each match. | Requires SDK 1.2 and some review time. Recommended. |
| Suggest new definitions | Helps a new library with no photo labels. | Separate label creation is a separate database action. It can leave unused definitions after cancellation or Undo. Design a separate create-and-review screen before enabling. |
| Auto-apply above a threshold | Can save significant time on large imports. | Thresholds drift by label, model, prompt and image domain. False positives become persistent. Reserve for explicitly opted-in labels after calibration and add an audit/undo mechanism. |
| Replace existing labels | Easy way to rebuild a wholly machine-managed collection. | Can erase manual organization. The SDK 1.2 label API exposes no replace or clear operation. |
| Background folder scanning | Useful for future imports. | Needs new host scope, consent, file identity, throttling, cancellation, indexing and clear network/placeholder policies. The scaffold reads only selected files. |

**Scoring.** Follow the [FixRes inference example](https://huggingface.co/docs/transformers/en/model_doc/siglip2). Encode `This is a photo of {term}.` in lowercase using the pack’s Gemma vocabulary, one EOS, no BOS, and right padding to 64 positions. Pass tokens and RGB pixels normalized to the range −1 to 1. The combined export returns scaled, biased `logits_per_image`. Apply sigmoid once per image–label pair. Softmax across labels would force unrelated tags to compete. Scores are uncalibrated. The default minimum of 0.001 is a permissive trial filter because 0.100 hid every best match in this small test. A threshold of zero always offers a ranking, even on irrelevant photos. Small changes with orientation, quantization and batch composition are expected.

**Vocabulary.** A list of 1–40 explicit terms avoids scoring workflow labels and sending private names to an external service. Use a short concrete alias to map a personal term to visual content. For non-English libraries compare native terms with English aliases on the same examples. The prompt frame remains English. [The authors](https://arxiv.org/html/2502.14786v1) describe a heavily English-weighted training mix. Limit closely overlapping terms where possible. Personalization from user-confirmed examples could later use per-label image feature averages or a [few-shot cache](https://arxiv.org/abs/2207.09519). That introduces new local data, retention and invalidation requirements.

**Calibration before unattended writing.** Start with a few hundred representative photos and hard negatives, including screenshots, documents, empty scenes, uncommon subjects, duplicates, low light and pictures with no valid tag. Split by shoot or folder so adjacent shots cannot leak into the holdout. Label every relevant concept manually. Tune per-label cutoffs on the calibration portion, then freeze them and measure precision, recall, missed-label rate, no-match rate, user corrections and time saved on the held-out folders. Report counts and uncertainty for rare terms. Keep rare or sensitive labels manual. [OpenCLIP’s multi-label evaluation guide](https://github.com/mlfoundations/open_clip/blob/main/docs/multilabel_zeroshot.md) covers the distinction between ranking and threshold performance. Repeat after changing any weights, prompts, resolution or decoder.

## Execution and distribution options

| Route | Strengths | Costs |
| --- | --- | --- |
| Built-in [Windows ML](https://learn.microsoft.com/en-us/uwp/api/windows.ai.machinelearning.learningmodel) on CPU, implemented | Managed three-file plugin, no Python, separate service, GPU or embedded native runtime required. | Native work shares SumaFile’s process. Cancellation takes effect between native operations. Older systems may lack graph operators. [Windows version compatibility](https://learn.microsoft.com/en-us/windows/ai/windows-ml/onnx-versions) varies. |
| Pinned [ONNX Runtime](https://onnxruntime.ai/docs/get-started/with-csharp.html) in a separate backend | Consistent runtime across OS builds, isolated decoder/model failures, memory and thread limits, ability to terminate a hung worker. | Adds native payload, protocol, startup and notice work. Start the inference session after the plugin handshake. Design operation IDs for cancellation. Review [runtime telemetry](https://github.com/microsoft/onnxruntime/blob/main/docs/Privacy.md). |
| [Windows App SDK ML](https://learn.microsoft.com/en-us/windows/ai/new-windows-ml/overview) and acceleration | Potential throughput and efficiency gains on supported hardware. | Drivers, operator coverage and possible provider downloads need testing. Keep an offline CPU path. |
| Separate local Python or model server | Easy experimentation with custom models and captions. | Larger install, dependency conflicts, server lifetime and local access controls. Requires explicit offline and model management. |
| Split text and vision graphs | Cache prompt embeddings and amortize text encoding for large repeated batches. | Must reproduce the correct model-specific scale and bias, key caches to exact weights and prompts and handle invalidation. The combined graph keeps the first version easy to validate. |

Keep weights outside `.sfplugin`. The host installer allows 512 MiB of uncompressed content, but the curated marketplace build expects just three files. External packs avoid a large plugin update for every UI change. A local model chooser is more setup work. An optional one-click downloader would require a networking disclosure, opt-in, disk check, verified staging, cancellation and clear failure handling.

Google’s [224](https://huggingface.co/google/siglip2-base-patch16-224) and [384](https://huggingface.co/google/siglip2-base-patch16-384) model cards and the ONNX exports identify Apache-2.0. The ONNX files are community conversions. [The pins](models.json) record exact revisions, sizes and SHA-256s. Hashes detect drift from those files. They do not establish training provenance or equivalent performance. Before distributing weights, review [Apache 2.0 redistribution conditions](https://www.apache.org/licenses/LICENSE-2.0), tokenizer attribution, notices and conversion provenance separately from the host’s MIT source license. The Auto-Tagger package contains no weights or photos.
