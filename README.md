# SumaFile plugins

Windows x64 extensions for [SumaFile](https://github.com/conniecombs/SumaFile). This repository builds the three bundled plugins and two offline marketplace packages together. Each plugin owns its manifest, version and data. The host owns installation, capability review and bundled approvals.

| Plugin | Implementation | Delivery |
| --- | --- | --- |
| [7-Zip](plugins/sevenzip) | Rust backend and bundled 7-Zip tools | Bundled |
| [Git](plugins/git) | WinUI, model and Rust backend using Git for Windows | Bundled |
| [Remote](plugins/remote) | WinUI, model and FTP/SFTP backend | Bundled |
| [Text Inspector](plugins/text-inspector) | Managed UI | Optional |
| [File Mix](plugins/file-mix) | Managed UI | Optional |

## Build on Windows

Use Windows x64 with Git, MSVC C++ tools, the Windows SDK, [Node](.node-version), [Rust](rust-toolchain.toml) with rustfmt and Clippy, and the [.NET SDK](global.json). From a clean checkout, run this in PowerShell.

```powershell
node scripts/build.mjs --test
node scripts/build.mjs --configuration Release
```

The bootstrap fetches the exact [host revision](sdk.lock.json) to `.sdk/SumaFile` for the SDK, protocol, transfer crate and notice rules. It packs the SDK locally and uses its managed assembly at compile time only. A checkout with the required commit can supply the source offline via `--sdk-source ..\SumaFile` if toolchains and package caches are already populated. Use `--sdk-only` to prepare the solution for editing. When updating the SDK pin, set aside the old ignored `.sdk` folder and bootstrap again.

Run `node scripts/build.mjs --check-only` to test work in progress. Only clean revisions produce packages. The build prints a unique folder under `artifacts` unless `--output` specifies a new directory. Its `set` contains three plugin directories, two unopened packages and `set.json`. The index records the configuration, commits, IDs, versions, SDK requirements and file hashes. The index digest, dependency inventory and notices sit beside the set. SumaFile verifies the inputs and produces its own bundled list. This build does not sign, install or publish anything.

## Development

- Add Rust dependencies to the [workspace](Cargo.toml) and reference them from the consuming crates. Keep plugin-only test support outside the shipping executables.
- Manage NuGet versions in [Directory.Packages.props](Directory.Packages.props). The [shared UI sources](plugins/shared/ui) compile into their consumers. Keep each plugin independently loadable.
- Change plugin versions in their manifests and keep package lockfiles current. Check all consumers of a shared change.
- See the [starter](templates/sumafile-plugin/README.md), [SDK and protocol guide](https://github.com/conniecombs/SumaFile/blob/f23534f74624d7b8d6f6acd8ab5c61ab4927dcb9/docs/PLUGINS.md) and [imported history](HISTORY.md).

The Remote test server and template are test inputs. Neither ships in the plugin set. The app repository runs integration tests with the real plugin host and controls which tested revision ships. See [LICENSE](LICENSE) and the [7-Zip license](third_party/7zip/win-x64/License.txt).
