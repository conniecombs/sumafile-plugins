# SumaFile plugin template

A starter plugin, `com.example.template`, to copy and make your own. SumaFile loads the C# UI in
`ui/Example.Plugin` into its own process and starts the Rust backend in `backend/` as a separate
process. They communicate over a named pipe.

It contributes one command, **Example: echo the greeting**, and one setting, **Greeting**. The command reads the
setting, sends it to the backend's `example.echo` method and shows the reply in SumaFile's message bar.

See the [SumaFile plugin guide](https://github.com/conniecombs/SumaFile/blob/f23534f74624d7b8d6f6acd8ab5c61ab4927dcb9/docs/PLUGINS.md) for manifest fields, contributions, threading,
the backend protocol and consent rules. To build a standalone copy, follow
[Outside this repository](#outside-this-repository).

## What is in the folder

```text
templates/sumafile-plugin/
  plugin.json                  the manifest: id, UI assembly, backend, the command and the setting
  stage.ps1                    builds both halves and stages a plugin folder
  ui/
    Directory.Build.props      build settings and plugin version
    Directory.Build.targets
    Example.Plugin/
      Example.Plugin.csproj    net10.0-windows, WinUI-free; the SDK is a compile-only reference
      ExamplePlugin.cs         IPlugin + ICommandHandler: the echo command
      packages.lock.json
  backend/
    Cargo.toml                 example-plugin-backend, on the sumafile-plugin helper crate
    src/main.rs                parses --pipe-name and --data-dir, then serves the pipe
    src/handler.rs             example.echo { text } -> { text, length }, and its tests
```

`plugin.json` declares the backend with `"activateOn": "first-call"`: SumaFile starts it the first time the UI half
calls `InvokeBackendAsync`, not at startup. The UI half needs no WinUI. A plugin that builds WinUI elements (panels,
sidebar sections, a settings page, its own windows) targets `net10.0-windows10.0.19041.0` instead and takes
`Microsoft.WindowsAppSDK` and `Microsoft.Windows.SDK.BuildTools` compile-only (`ExcludeAssets="runtime"`,
`PrivateAssets="all"`), as `plugins/git/ui/SumaFile.Git` does. Build that UI in code: compiled XAML does not load from
a plugin folder.

## Build and test

From the root of `sumafile-plugins` on Windows x64, bootstrap the pinned SumaFile SDK before
building the Cargo workspace member and the UI project in `SumaFile.Plugins.sln`.

```powershell
node scripts/build.mjs --sdk-only
cargo test --locked -p example-plugin-backend
dotnet build templates\sumafile-plugin\ui\Example.Plugin\Example.Plugin.csproj -c Debug
```

## Stage a plugin folder

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File templates\sumafile-plugin\stage.ps1
# or: -Configuration Release
```

`stage.ps1` builds both halves, writes a fresh plugin folder and prints its path:

```text
target\template-plugins\com.example.template\
  plugin.json
  Example.Plugin.dll
  Example.Plugin.deps.json
  example-plugin-backend.exe
```

The staged folder is under Cargo's target directory. Inside `sumafile-plugins` the default is
`target\`. A copy outside any workspace stages under `backend\target\`. Use the path that
`stage.ps1` prints.

The folder name must be the plugin ID. SumaFile supplies `SimpleFile.PluginSdk.dll` at runtime.
Keep the SDK DLL out of the plugin folder.

## Load it in SumaFile

SumaFile scans the `plugins` folder next to `SumaFile.exe`. For development, point `SUMAFILE_PLUGIN_ROOTS` at the
staging folder instead. It is a semicolon-separated list that **replaces** the default, so name the app's own `plugins`
folder too if you want the bundled plugins (7-Zip, FTP/SFTP, Git) alongside yours:

```powershell
$env:SUMAFILE_PLUGIN_ROOTS = (Resolve-Path target\template-plugins).Path
# with the bundled plugins: "<SumaFile folder>\plugins;" + (Resolve-Path target\template-plugins).Path
# Start SumaFile.exe from this PowerShell window.
```

`plugins.log` (next to `SumaFile.exe`) gets a `[warn]` line naming the roots in effect, and every load error.

## Consent

SumaFile never runs a plugin it has not been told to trust. The first time it finds the plugin it asks **Enable
plugin?**, showing its name, publisher, version, permissions (`backend-process`), the fact that it runs a backend
process, and its signature state (Unsigned until you sign it). Choose **Enable**. After **Keep disabled**, Settings >
Plugins lists **Example plugin** as waiting for your approval; open the plugin's own page from there and choose
**Review…** to be asked again. Once enabled, the command appears in the command palette (`Ctrl+Shift+P`) and the
**Greeting** setting on the plugin's page under Settings > Plugins.

The plugin waits for consent again when its `plugin.json`, its signature state or its folder changes, and after it is
installed from a file or removed. The guide has the rules under
[Trust and consent](https://github.com/conniecombs/SumaFile/blob/f23534f74624d7b8d6f6acd8ab5c61ab4927dcb9/docs/PLUGINS.md#trust-and-consent).

## Sign it

A signature lets SumaFile show **Signed · key <fingerprint>** in the consent dialog. You can
also enable an unsigned plugin. The pinned host checkout includes the signing tool.

```powershell
# Generate a key pair once. Keep signing-key.pem private and outside every repository.
node .sdk\SumaFile\scripts\sign-plugin.mjs keygen --out $HOME\sumafile-keys
```

`keygen` prints `publisher.publicKey`. Put it in `plugin.json`:

```json
"publisher": { "name": "Example Publisher", "publicKey": "<the printed base64 key>" }
```

Then stage the folder again and sign it as the last step. `stage.ps1` starts from an empty folder each time, and any
change to the folder after signing breaks the signature:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File templates\sumafile-plugin\stage.ps1 -Configuration Release
node .sdk\SumaFile\scripts\sign-plugin.mjs sign target\template-plugins\com.example.template --key $HOME\sumafile-keys\signing-key.pem
node .sdk\SumaFile\scripts\sign-plugin.mjs verify target\template-plugins\com.example.template
```

`verify` checks the folder the way SumaFile does. What a signature proves, the `signature.json` format and what `sign`
refuses are in the guide under [Signing](https://github.com/conniecombs/SumaFile/blob/f23534f74624d7b8d6f6acd8ab5c61ab4927dcb9/docs/PLUGINS.md#signing).

## Package it as a `.sfplugin`

A `.sfplugin` is a zip of the plugin folder's contents, with `plugin.json` at the root of the zip (not inside a
`com.example.template` folder). Windows PowerShell's `Compress-Archive` only writes `.zip` names, so rename it after:

```powershell
$folder = "target\template-plugins\com.example.template"
Compress-Archive -Path "$folder\*" -DestinationPath target\com.example.template.zip -Force
Move-Item target\com.example.template.zip target\com.example.template-0.1.0.sfplugin -Force
```

Users install it with Settings > Plugins > Install from file; the plugin then waits for their consent. What the
installer refuses is in the guide under
[Packaging and installing a `.sfplugin`](https://github.com/conniecombs/SumaFile/blob/f23534f74624d7b8d6f6acd8ab5c61ab4927dcb9/docs/PLUGINS.md#packaging-and-installing-a-sfplugin).

## Make it yours

Rename consistently, then rebuild and re-stage. `stage.ps1` names the UI project, the UI assembly and the backend
executable itself, so it changes with them:

- the id: `plugin.json` `id`, `PLUGIN_ID` in `backend/src/handler.rs`, `EchoCommand` in `ExamplePlugin.cs` and
  `$pluginId` in `stage.ps1` (the staged folder is named after it);
- `name`, `version` (keep `plugin.json`, `backend/Cargo.toml` and `ui/Directory.Build.props` on the same version) and
  `publisher` (`plugin.json`, and `<Authors>` in `ui/Directory.Build.props`);
- the UI assembly: `ui.assembly` in `plugin.json`, `<AssemblyName>` in `Example.Plugin.csproj`, and
  `Example.Plugin.dll` in `stage.ps1`. When the project folder or the `.csproj` file is renamed, `$uiProject` in
  `stage.ps1` (`ui\Example.Plugin\Example.Plugin.csproj`) changes too;
- the entry type: `ui.entryType` in `plugin.json` is the namespace and class name in `ExamplePlugin.cs`
  (`Example.Plugin.ExamplePlugin`); `<RootNamespace>` in `Example.Plugin.csproj` names the same namespace;
- the backend executable: `backend.executable` in `plugin.json`, the `[[bin]]` name in `backend/Cargo.toml` and
  `example-plugin-backend.exe` in `stage.ps1`;
- the methods: add them to `ExampleHandler::handle`, with tests on `HostClient::fake`.

## Outside this repository

Run `node scripts/build.mjs --sdk-only` in `sumafile-plugins`. The examples below assume the checkout
lives at `C:\src\sumafile-plugins`. Substitute your own path. The template uses a local NuGet
package and Rust helper crate without requiring public registry publication.

1. Copy `templates\sumafile-plugin` into a new directory outside this workspace. Add a
   `nuget.config` next to the copy's `plugin.json` to locate the SDK package.

   ```xml
   <?xml version="1.0" encoding="utf-8"?>
   <configuration>
     <packageSources>
       <add key="sumafile-local" value="C:\src\sumafile-plugins\.sdk\packages" />
     </packageSources>
   </configuration>
   ```

2. In `ui/Example.Plugin/Example.Plugin.csproj` replace the `SimpleFile.PluginSdk` assembly reference
   with a compile-only package reference and run `dotnet restore --force-evaluate` in
   `ui/Example.Plugin` to update `packages.lock.json`.

   ```xml
   <PackageReference Include="SumaFile.PluginSdk" Version="1.1.0" ExcludeAssets="runtime" PrivateAssets="all" />
   ```

3. Edit the two existing `sumafile-plugin` dependency paths in `backend/Cargo.toml`.
   Keep the other dependencies in both sections.

   ```toml
   [dependencies]
   sumafile-plugin = { path = "C:/src/sumafile-plugins/.sdk/SumaFile/crates/sumafile-plugin" }

   [dev-dependencies]
   sumafile-plugin = { path = "C:/src/sumafile-plugins/.sdk/SumaFile/crates/sumafile-plugin", features = ["test-support"] }
   ```

4. Use the tool versions from the plugin repository's `global.json` and `rust-toolchain.toml`,
   then run `powershell -NoProfile -ExecutionPolicy Bypass -File .\stage.ps1` from the copy.
   If you sign the result, use the full path to `.sdk\SumaFile\scripts\sign-plugin.mjs`.

Match the SDK package version to the plugin manifest’s `sdkVersion` (`1.1.0`). For SDK and assembly
compatibility see
[`plugin.json` reference](https://github.com/conniecombs/SumaFile/blob/f23534f74624d7b8d6f6acd8ab5c61ab4927dcb9/docs/PLUGINS.md#pluginjson-reference) and
[Host-shared assemblies](https://github.com/conniecombs/SumaFile/blob/f23534f74624d7b8d6f6acd8ab5c61ab4927dcb9/docs/PLUGINS.md#host-shared-assemblies).
