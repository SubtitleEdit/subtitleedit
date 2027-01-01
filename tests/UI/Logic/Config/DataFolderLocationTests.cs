using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic.Config;

/// <summary>
/// Pins where user data lives. The portable check used to rely on
/// <c>ExePath.StartsWith(programFilesX86)</c> with an empty path off Windows, which is always
/// true - so every non-Windows install landed in the per-user folder by accident. That outcome
/// is the intended one and is now explicit; these tests exist because "correcting" the check
/// into real portable detection would move the data folder out from under existing macOS and
/// Linux users, losing their settings, dictionaries and themes.
/// </summary>
public class DataFolderLocationTests
{
    [Fact]
    public void NonWindows_IsNeverPortable_AndUsesThePerUserDataFolder()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Subtitle Edit");

        Assert.False(Se.IsPortable);
        Assert.Equal(expected, Se.DataFolder);
    }

    /// <summary>
    /// Off Windows <c>GetFolderPath(ApplicationData)</c> returns an empty string when the folder
    /// does not exist yet, so <c>Path.Combine(..., "Subtitle Edit")</c> used to yield the bare
    /// relative "Subtitle Edit" - settings, dictionaries and themes then landed in whatever
    /// directory the app happened to be started from. Anything absolute beats that.
    /// </summary>
    [Fact]
    public void MissingApplicationDataFolder_FallsBackToTheExeFolder_NeverARelativePath()
    {
        var resolved = Se.ResolveDataFolder(isPortable: false, Se.ExePath, appDataFolder: string.Empty);

        Assert.Equal(Se.ExePath, resolved);
        Assert.True(Path.IsPathRooted(resolved), $"\"{resolved}\" is not an absolute path.");
    }

    /// <summary>
    /// Pins the lookup itself, where both failure modes live: <c>SpecialFolderOption.None</c>
    /// returns an empty string for a folder that does not exist yet - the empty string that made
    /// DataFolder relative in the first place - while <c>SpecialFolderOption.Create</c> creates
    /// the folder here, and throws when it cannot, which inside Se's static constructor kills the
    /// app at startup. DoNotVerify does neither.
    /// <para>
    /// Linux only, because that is where the bug lives: macOS resolves the folder through
    /// NSSearchPath and ignores XDG_CONFIG_HOME, and on Windows %AppData% always exists.
    /// </para>
    /// </summary>
    [Fact]
    public void ApplicationDataLookup_ReturnsAMissingFolder_WithoutEmptyingItOrCreatingIt()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var missing = Path.Combine(Path.GetTempPath(), "se-missing-appdata-" + Guid.NewGuid().ToString("N"));
        var original = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        try
        {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", missing);

            var folder = Se.GetApplicationDataFolder();

            Assert.Equal(missing, folder);
            Assert.False(Directory.Exists(folder), $"\"{folder}\" was created by merely looking it up.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", original);
            if (Directory.Exists(missing))
            {
                Directory.Delete(missing, recursive: true);
            }
        }
    }

    [Fact]
    public void Portable_WindowsOutsideProgramFiles_DoesNotProbeWritability()
    {
        var portable = Se.DetermineIsPortable(
            isWindows: true,
            exePath: @"D:\Tools\SubtitleEdit\",
            programFiles: @"C:\Program Files",
            programFilesX86: @"C:\Program Files (x86)",
            isDirectoryWritable: _ => throw new InvalidOperationException("must not probe"));

        Assert.True(portable);
    }

    [Fact]
    public void Portable_WindowsInWritableProgramFilesSubfolder_IsPortable()
    {
        // A portable zip under Program Files with write permission granted on
        // its subfolder stays portable instead of falling back to %AppData%.
        var portable = Se.DetermineIsPortable(
            isWindows: true,
            exePath: @"C:\Program Files\Ripping\Subtitles\SubtitleEdit\",
            programFiles: @"C:\Program Files",
            programFilesX86: @"C:\Program Files (x86)",
            isDirectoryWritable: _ => true);

        Assert.True(portable);
    }

    [Fact]
    public void Portable_WindowsInReadOnlyProgramFiles_IsNotPortable()
    {
        var portable = Se.DetermineIsPortable(
            isWindows: true,
            exePath: @"C:\Program Files\Subtitle Edit\",
            programFiles: @"C:\Program Files",
            programFilesX86: @"C:\Program Files (x86)",
            isDirectoryWritable: _ => false);

        Assert.False(portable);
    }

    [Fact]
    public void Portable_NonWindows_IsNeverPortable_EvenWhenWritable()
    {
        var portable = Se.DetermineIsPortable(
            isWindows: false,
            exePath: "/home/user/SubtitleEdit/",
            programFiles: string.Empty,
            programFilesX86: string.Empty,
            isDirectoryWritable: _ => true);

        Assert.False(portable);
    }

    [Fact]
    public void IsDirectoryWritable_TempFolder_True_AndLeavesNoProbeFile()
    {
        var folder = Path.Combine(Path.GetTempPath(), "se-writable-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            Assert.True(Se.IsDirectoryWritable(folder));
            Assert.Empty(Directory.GetFiles(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void IsDirectoryWritable_MissingFolder_False()
    {
        var folder = Path.Combine(Path.GetTempPath(), "se-missing-" + Guid.NewGuid().ToString("N"));

        Assert.False(Se.IsDirectoryWritable(folder));
    }

    /// <summary>
    /// Every runtime folder hangs off DataFolder, so pinning that pins the rest. Guards against
    /// a stray absolute or working-directory-relative path creeping back in.
    /// </summary>
    [Fact]
    public void RuntimeFolders_AreAllUnderTheDataFolder()
    {
        string[] folders = [Se.ThemesFolder, Se.TranslationFolder, Se.OcrFolder, Se.SevenZipFolder];

        foreach (var folder in folders)
        {
            Assert.True(
                Path.IsPathRooted(folder),
                $"\"{folder}\" is not an absolute path - it would resolve against the working directory.");
            Assert.StartsWith(Se.DataFolder, folder, StringComparison.Ordinal);
        }
    }
}
