using Microsoft.Win32;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic.Platform.Windows;

namespace UITests.Features.Options.Settings;

public class FileTypeAssociationsTests
{
    [Fact]
    public void Save_ReportsOnlyUnfulfilledEditsAndRestoresActualDefaults()
    {
        FileTypeAssociationViewModel[] items =
        [
            new() { Extension = ".srt", IsAssociated = true },
            new() { Extension = ".ass", IsAssociated = true },
            new() { Extension = ".sub", InitialIsAssociated = true },
            new() { Extension = ".vtt" },
        ];
        var notified = false;
        items[0].PropertyChanged += (_, e) => notified |= e.PropertyName == nameof(FileTypeAssociationViewModel.IsAssociated);

        var unresolved = FileTypeAssociationsManager.Refresh(items, ext => ext != ".srt");

        Assert.Equal([".srt", ".sub"], unresolved);
        Assert.True(notified);
        Assert.False(items[0].IsAssociated);
        Assert.All(items.Skip(1), item => Assert.True(item.IsAssociated));
        Assert.All(items, item => Assert.Equal(item.IsAssociated, item.InitialIsAssociated));
    }

    [Fact]
    public void Reactivation_ReflectsWindowsChangesWithoutLosingPendingEdits()
    {
        var edited = new FileTypeAssociationViewModel { Extension = ".ass", IsAssociated = true };
        var unchanged = new FileTypeAssociationViewModel { Extension = ".srt" };

        FileTypeAssociationsManager.Refresh([edited, unchanged], ext => ext == ".srt", preserveEdits: true);

        Assert.True(edited.IsAssociated);
        Assert.False(edited.InitialIsAssociated);
        Assert.True(unchanged.IsAssociated);
        Assert.True(unchanged.InitialIsAssociated);
    }

    [Fact]
    public void Registration_PublishesCapabilitiesWithoutReplacingAnExistingHandler()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Requires the Windows registry.");
            return;
        }

        var path = $@"Software\SubtitleEditTests-{Guid.NewGuid():N}";
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(path);
            using var existing = root.CreateSubKey(@"Software\Classes\.srt");
            existing.SetValue("", "OtherApp");
            const string exe = @"C:\Program Files\Subtitle Edit\SubtitleEdit.exe";
            FileTypeAssociationsHelper.WriteRegistration(root, exe, [(".srt", ""), (".ass", "")]);

            Assert.Equal("OtherApp", existing.GetValue(""));
            using var apps = root.OpenSubKey(@"Software\RegisteredApplications");
            var capabilities = Assert.IsType<string>(apps!.GetValue("SubtitleEdit5"));
            using var types = root.OpenSubKey(capabilities + @"\FileAssociations");
            foreach (var ext in new[] { ".srt", ".ass" })
            {
                var progId = Assert.IsType<string>(types!.GetValue(ext));
                using var command = root.OpenSubKey($@"Software\Classes\{progId}\shell\open\command");
                Assert.Equal($"\"{exe}\" \"%1\"", command!.GetValue(""));
                using var openWith = root.OpenSubKey($@"Software\Classes\{ext}\OpenWithProgids");
                Assert.Contains(progId, openWith!.GetValueNames());
            }
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, false);
        }
    }
}
