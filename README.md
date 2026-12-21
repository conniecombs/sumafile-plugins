# SumaFile plugins

Windows x64 extensions for [SumaFile](https://github.com/conniecombs/SumaFile). This repository builds the three bundled plugins and three offline marketplace packages together. Each plugin owns its manifest, version and data. The host owns installation, capability review and bundled approvals.

| Plugin | Implementation | Delivery |
| --- | --- | --- |
| [7-Zip](plugins/sevenzip) | Rust backend and bundled 7-Zip tools | Bundled |
| [Git](plugins/git) | WinUI, model and Rust backend using Git for Windows | Bundled |
| [Remote](plugins/remote) | WinUI, model and FTP/SFTP backend | Bundled |
| [Text Inspector](plugins/text-inspector) | Managed UI | Optional |
| [File Mix](plugins/file-mix) | Managed UI | Optional |
| [Intelligent Auto-Tagger](plugins/intelligent-auto-tagger) | WinUI and local SigLIP 2 inference | Optional |

Intelligent Auto-Tagger adds reviewed or explicitly authorized automatic matches to existing SumaFile labels. Use [Manage image tagging models](plugins/intelligent-auto-tagger/README.md#get-a-model) to choose a local pack or request a verified download. Photo processing is local. Builds never fetch model weights.

## Build on Windows

Use Windows x64 with Git, MSVC C++ tools, the Windows SDK, [Node](.node-version), [Rust](rust-toolchain.toml) with rustfmt and Clippy, and the [.NET SDK](global.json). From a clean checkout, run this in PowerShell.

```powershell
node scripts/build.mjs --test
node scripts/build.mjs --configuration Release
```

The bootstrap fetches the exact [host revision](sdk.lock.json) to `.sdk/SumaFile` for the SDK, protocol, transfer crate and notice rules. It packs the SDK locally and uses its managed assembly at compile time only. A checkout with the required commit can supply the source offline via `--sdk-source ..\SumaFile` if toolchains and package caches are already populated. Use `--sdk-only` to prepare the solution for editing. When updating the SDK pin, set aside the old ignored `.sdk` folder and bootstrap again.

Run `node scripts/build.mjs --check-only` to test work in progress. Only clean revisions produce packages. The build prints a unique folder under `artifacts` unless `--output` specifies a new directory. Its `set` contains three plugin directories, three unopened packages and `set.json`. The index records the configuration, commits, IDs, versions, SDK requirements and file hashes. The index digest, dependency inventory and notices sit beside the set. SumaFile verifies the inputs and produces its own bundled list. This build does not sign, install or publish anything.

## Development

- Add Rust dependencies to the [workspace](Cargo.toml) and reference them from the consuming crates. Keep plugin-only test support outside the shipping executables.
- Git and Remote link [plugin-log](crates/plugin-log) into each backend. Pass the binary name to `StderrLogger` so the host can attribute warnings and errors. Their process tests use [plugin-test-host](crates/plugin-test-host) as a dev-dependency. Each suite configures its own command and data directory. The shared host checks the handshake against that plugin's manifest and verifies clean exit on disconnect.
- Manage NuGet versions in [Directory.Packages.props](Directory.Packages.props). The [shared UI sources](plugins/shared/ui) compile into their consumers. Keep each plugin independently loadable.
- Change plugin versions in their manifests and keep package lockfiles current. Check all consumers of a shared change.
- See the [starter](templates/sumafile-plugin/README.md), [SDK and protocol guide](https://github.com/conniecombs/SumaFile/blob/a3caf07d07e338bb77ed1e42cead744b2a39da12/docs/PLUGINS.md) and [imported history](HISTORY.md).

The Remote test server and template are test inputs. Neither ships in the plugin set. The app repository runs integration tests with the real plugin host and controls which tested revision ships. See [LICENSE](LICENSE) and the [7-Zip license](third_party/7zip/win-x64/License.txt).
