using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;

namespace SumaFile.Plugins.Tests;

/// <summary>
/// The helpers the bundled plugins' WinUI assemblies share (<c>plugins\shared\ui</c>) and their shared build files
/// (<c>plugins\Directory.Build.props</c> and <c>.targets</c>).
/// </summary>
public class PluginSharedUiTests
{
    private static readonly (string Name, string Project)[] Plugins =
    [
        ("git", "SumaFile.Git"),
        ("remote", "SumaFile.Remote"),
    ];

    /// <summary>The helpers are plugin UI code like any other, and follow its rules.</summary>
    [Fact]
    public void TheSharedHelpers_FollowThePluginUiRules()
    {
        var files = Directory.GetFiles(SharedUiRoot(), "*.cs");
        Assert.Contains(files, file => Path.GetFileName(file) == "Xaml.cs");
        Assert.Contains(files, file => Path.GetFileName(file) == "ListRows.cs");
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.Contains("namespace SumaFile.Plugins.Ui;", text);
            Assert.Contains("internal static class", text);
            Assert.False(text.Contains("{Binding", StringComparison.Ordinal), $"{file} uses {{Binding}}.");
            Assert.False(text.Contains("x:Bind", StringComparison.Ordinal), $"{file} uses x:Bind.");
            Assert.False(text.Contains("InitializeComponent", StringComparison.Ordinal), $"{file} calls InitializeComponent.");
            Assert.False(text.Contains("{StaticResource", StringComparison.Ordinal), $"{file} uses {{StaticResource}}.");
            Assert.False(text.Contains("GetTempPath", StringComparison.Ordinal), $"{file} resolves the temp folder.");
            Assert.False(text.Contains("SpecialFolder", StringComparison.Ordinal), $"{file} resolves a user folder.");
            Assert.False(text.Contains("DialogHost", StringComparison.Ordinal), $"{file} uses the App's DialogHost.");
            Assert.False(text.Contains(".ShowAsync()", StringComparison.Ordinal), $"{file} shows a dialog around the host gate.");
        }
    }

    /// <summary>
    /// Each plugin compiles the one shared copy. A plugin's assemblies load in its own context, so the helpers are
    /// shared as source; a copy of its own in a plugin would drift from the other plugin's.
    /// </summary>
    [Fact]
    public void BothBundledPluginUis_CompileTheSharedHelpersAndKeepNoCopy()
    {
        var targets = File.ReadAllText(Path.Combine(RepoRoot(), "plugins", "Directory.Build.targets"));
        Assert.Contains(@"shared\ui\*.cs", targets);
        Assert.Contains("'$(UsesPluginUiHelpers)' == 'true'", targets);
        Assert.Contains("<Using Include=\"SumaFile.Plugins.Ui\" />", targets);

        foreach (var (name, project) in Plugins)
        {
            var ui = Path.Combine(RepoRoot(), "plugins", name, "ui");
            var csproj = File.ReadAllText(Path.Combine(ui, project, project + ".csproj"));
            Assert.Contains("<UsesPluginUiHelpers>true</UsesPluginUiHelpers>", csproj);
            Assert.False(File.Exists(Path.Combine(ui, project, "Views", "Xaml.cs")), $"{project} has its own Xaml.cs.");
            Assert.False(File.Exists(Path.Combine(ui, project, "Views", "ListRows.cs")), $"{project} has its own ListRows.cs.");
            // One set of build files for the bundled plugins, in plugins\.
            Assert.False(File.Exists(Path.Combine(ui, "Directory.Build.props")), $"{name} has its own Directory.Build.props.");
            Assert.False(File.Exists(Path.Combine(ui, "Directory.Build.targets")), $"{name} has its own Directory.Build.targets.");
        }
    }

    // Read PE metadata so these tests do not need a WinUI dispatcher or the running host.
    [Theory]
    [InlineData("plugins/git", "SumaFile.Git", true, true)]
    [InlineData("plugins/remote", "SumaFile.Remote", true, true)]
    [InlineData("plugins/intelligent-auto-tagger", "SumaFile.IntelligentAutoTagger", true, false)]
    [InlineData("plugins/file-mix", "SumaFile.FileMix", false, false)]
    [InlineData("plugins/text-inspector", "SumaFile.TextInspector", false, false)]
    [InlineData("templates/sumafile-plugin", "Example.Plugin", false, false)]
    public void ManagedOutput_MatchesManifestAndBindsToHostSdk(string path, string project, bool winUi, bool hasModelAssembly)
    {
        var configuration = typeof(PluginSharedUiTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        var folder = Path.Combine(RepoRoot(), path);
        var framework = winUi ? "net10.0-windows10.0.19041.0" : "net10.0-windows";
        var output = Path.Combine(folder, "ui", project, "bin", configuration, framework);
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "plugin.json")));
        var version = Version.Parse(manifest.RootElement.GetProperty("version").GetString()!);
        var sdkVersion = Version.Parse(manifest.RootElement.GetProperty("sdkVersion").GetString()!);
        var ui = manifest.RootElement.GetProperty("ui").GetProperty("assembly").GetString()!;
        Assert.Equal(project + ".dll", ui);
        Assert.False(File.Exists(Path.Combine(output, "SimpleFile.PluginSdk.dll")));
        string[] assemblies = hasModelAssembly ? [ui, project + ".Model.dll"] : [ui];
        foreach (var assembly in assemblies)
        {
            using var stream = File.OpenRead(Path.Combine(output, assembly));
            using var reader = new PEReader(stream);
            var metadata = reader.GetMetadataReader();
            Assert.Equal(version.ToString(3), metadata.GetAssemblyDefinition().Version.ToString(3));
            var sdk = Assert.Single(metadata.AssemblyReferences.Select(metadata.GetAssemblyReference),
                reference => metadata.GetString(reference.Name) == "SimpleFile.PluginSdk");
            Assert.Equal(sdkVersion.ToString(2), sdk.Version.ToString(2));
            Assert.Equal(typeof(SimpleFile.PluginSdk.IPlugin).Assembly.GetName().Version, sdk.Version);
        }
    }

    [Theory]
    [InlineData("file-mix", "SumaFile.FileMix", false)]
    [InlineData("intelligent-auto-tagger", "SumaFile.IntelligentAutoTagger", true)]
    [InlineData("text-inspector", "SumaFile.TextInspector", false)]
    public void MarketplaceArchive_MatchesBuiltFilesExactly(string name, string project, bool winUi)
    {
        var configuration = typeof(PluginSharedUiTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        var folder = Path.Combine(RepoRoot(), "plugins", name);
        var framework = winUi ? "net10.0-windows10.0.19041.0" : "net10.0-windows";
        var output = Path.Combine(folder, "ui", project, "bin", configuration, framework);
        using var zip = OpenMarketplaceArchive(project);
        var expected = new[] { "plugin.json", project + ".dll", project + ".deps.json" };
        Assert.Equal(expected.Order(StringComparer.Ordinal), zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
        foreach (var entry in zip.Entries)
        {
            var path = Path.Combine(entry.FullName == "plugin.json" ? folder : output, entry.FullName);
            using var entryData = entry.Open();
            using var original = File.OpenRead(path);
            Assert.Equal(SHA256.HashData(original), SHA256.HashData(entryData));
        }
    }

    internal static ZipArchive OpenMarketplaceArchive(string project)
    {
        var configuration = typeof(PluginSharedUiTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
        return ZipFile.OpenRead(Path.Combine(RepoRoot(), "target", "marketplace", configuration, project + ".sfplugin"));
    }

    private static string SharedUiRoot() => Path.Combine(RepoRoot(), "plugins", "shared", "ui");

    private static string RepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Cargo.toml"))
                && Directory.Exists(Path.Combine(directory.FullName, "plugins", "shared")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("No folder above " + AppContext.BaseDirectory + " holds Cargo.toml and plugins/shared.");
    }
}
