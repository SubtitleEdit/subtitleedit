using Nikse.SubtitleEdit.Logic.Plugins;

namespace UITests.Logic;

/// <summary>
/// Names and paths from the plugin index or a plugin's manifest must stay inside the folder
/// they belong to: no "." / "..", rooted paths or traversal (installer, launch path, data folder).
/// </summary>
public class PluginPathSafetyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "se-plugin-paths-" + Guid.NewGuid().ToString("N"));
    private readonly string _pluginsFolder;

    public PluginPathSafetyTests()
    {
        _pluginsFolder = Path.Combine(_root, "Plugins");
        Directory.CreateDirectory(_pluginsFolder);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    [Theory]
    [InlineData(null, "fb")]
    [InlineData("", "fb")]
    [InlineData("  ", "fb")]
    [InlineData(".", "fb")]
    [InlineData("..", "fb")]
    [InlineData(" ... ", "fb")]
    [InlineData("../evil", ".._evil")]
    [InlineData("a/b\\c", "a_b_c")]
    [InlineData("Lyrics", "Lyrics")]
    public void ToSafeFolderName_NeutralizesDotsAndSeparators(string? name, string expected)
    {
        Assert.Equal(expected, PluginPaths.ToSafeFolderName(name, "fb"));
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("../..")]
    [InlineData("../Other")]
    [InlineData(".hidden")]
    [InlineData("Data")]
    [InlineData("")]
    public void InstallFolder_AlwaysASingleSafeFolderInsidePlugins(string name)
    {
        var path = PluginDownloadService.GetInstallFolderPath(_pluginsFolder, name);

        Assert.Equal(Path.GetFullPath(_pluginsFolder), Path.GetDirectoryName(path));
        Assert.False(Path.GetFileName(path).StartsWith('.'));
        Assert.NotEqual("Data", Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void InstallFolder_UsesIndexName()
    {
        var path = PluginDownloadService.GetInstallFolderPath(_pluginsFolder, "Lyrics");
        Assert.Equal(Path.Combine(Path.GetFullPath(_pluginsFolder), "Lyrics"), path);
    }

    [Fact]
    public void ReplaceFolders_SwapsAndRemovesOldCopy()
    {
        var oldFolder = CreateFolderWithFile(Path.Combine(_pluginsFolder, "OldName"), "old.txt");
        var source = CreateFolderWithFile(Path.Combine(_pluginsFolder, ".tmp-x", "root"), "new.txt");
        var target = Path.Combine(_pluginsFolder, "Lyrics");

        PluginDownloadService.ReplaceFolders(_pluginsFolder, source, target, [oldFolder, target]);

        Assert.True(File.Exists(Path.Combine(target, "new.txt")));
        Assert.False(Directory.Exists(oldFolder));
        Assert.DoesNotContain(Directory.GetDirectories(_pluginsFolder), d => Path.GetFileName(d).StartsWith(".old-"));
    }

    [Fact]
    public void ReplaceFolders_RestoresOldCopyWhenMoveFails()
    {
        var oldFolder = CreateFolderWithFile(Path.Combine(_pluginsFolder, "Lyrics"), "old.txt");
        var missingSource = Path.Combine(_pluginsFolder, ".tmp-missing");

        Assert.ThrowsAny<IOException>(() =>
            PluginDownloadService.ReplaceFolders(_pluginsFolder, missingSource, oldFolder, [oldFolder]));

        Assert.True(File.Exists(Path.Combine(oldFolder, "old.txt")));
    }

    [Fact]
    public void ReplaceFolders_RefusesFolderOutsidePlugins()
    {
        var outside = CreateFolderWithFile(Path.Combine(_root, "Settings"), "settings.xml");
        var source = CreateFolderWithFile(Path.Combine(_pluginsFolder, ".tmp-y"), "new.txt");
        var target = Path.Combine(_pluginsFolder, "Lyrics");

        Assert.Throws<InvalidOperationException>(() =>
            PluginDownloadService.ReplaceFolders(_pluginsFolder, source, target, [outside, _pluginsFolder]));

        Assert.True(File.Exists(Path.Combine(outside, "settings.xml")));
        Assert.True(Directory.Exists(_pluginsFolder));
    }

    [Fact]
    public void LaunchPath_InsideFolderResolves()
    {
        var folder = CreateFolderWithFile(Path.Combine(_pluginsFolder, "Lyrics"), "run");
        var manifest = ManifestWithExecutable("run");

        Assert.Equal(Path.Combine(Path.GetFullPath(folder), "run"), PluginCatalog.ResolveLaunchPath(folder, manifest, usesDotnet: false));
    }

    [Fact]
    public void LaunchPath_TraversalAndRootedPathsRejected()
    {
        var folder = CreateFolderWithFile(Path.Combine(_pluginsFolder, "Lyrics"), "run");
        CreateFolderWithFile(Path.Combine(_pluginsFolder, "Other"), "run");
        var rooted = Path.Combine(folder, "run"); // exists, but rooted paths are never accepted

        Assert.Null(PluginCatalog.ResolveLaunchPath(folder, ManifestWithExecutable("../Other/run"), usesDotnet: false));
        Assert.Null(PluginCatalog.ResolveLaunchPath(folder, ManifestWithExecutable(rooted), usesDotnet: false));
        Assert.Null(PluginCatalog.ResolveLaunchPath(folder, new PluginManifest { Name = "x", Entry = "../Other/run" }, usesDotnet: true));
        Assert.Null(PluginCatalog.ResolveLaunchPath(folder, new PluginManifest { Name = "x", Entry = rooted }, usesDotnet: true));
    }

    private static PluginManifest ManifestWithExecutable(string executable)
    {
        return new PluginManifest
        {
            Name = "x",
            Executables = new PluginExecutables { Windows = executable, Macos = executable, Linux = executable },
        };
    }

    private static string CreateFolderWithFile(string folder, string fileName)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, fileName), [1]);
        return folder;
    }

    // An older install named its folder from the archive root, so "Tools" may hold another
    // plugin - installing a plugin named "Tools" must not delete it.
    [Fact]
    public void ChooseInstallFolderPath_SkipsFoldersOfOtherPlugins()
    {
        var root = Path.GetFullPath(_pluginsFolder);
        var tools = Path.Combine(root, "Tools");
        var tools2 = Path.Combine(root, "Tools (2)");

        Assert.Equal(tools, PluginDownloadService.ChooseInstallFolderPath(_pluginsFolder, "Tools", []));
        Assert.Equal(tools2, PluginDownloadService.ChooseInstallFolderPath(_pluginsFolder, "Tools", [tools]));
        Assert.Equal(Path.Combine(root, "Tools (3)"),
            PluginDownloadService.ChooseInstallFolderPath(_pluginsFolder, "Tools", [tools, tools2 + Path.DirectorySeparatorChar]));
    }
}
