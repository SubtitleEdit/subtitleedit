using System.Runtime.InteropServices;
using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Options.Settings;

public class LibMpvUpdateTests
{
    [Fact]
    public void DataFolderUpdateTakesPrecedenceOverSavedBundlePath()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var data = Path.Combine(folder.FullName, "downloaded.dll");
            var bundle = Path.Combine(folder.FullName, "bundled.dll");
            Assert.Null(SettingsViewModel.ResolveLibMpvPath(data, string.Empty, bundle));

            File.WriteAllText(bundle, "old");
            Assert.Equal(bundle, SettingsViewModel.ResolveLibMpvPath(data, string.Empty, bundle));

            File.WriteAllText(data, "new");
            Assert.Equal(data, SettingsViewModel.ResolveLibMpvPath(data, bundle, bundle));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(Architecture.X64,
        "f709c7ca8b183bec76b8158bf0c45c53018c63366750729352612f228ff7bdea",
        "0cdea144d82472c0fa7b74e6184d30cbea123d2bcad9f4f8dec9bded4fccb62a")]
    [InlineData(Architecture.Arm64,
        "1afe7d01a0f0b914b3042aba6373b88db5cee8820ea887a114fd3e6d29e1139e",
        "afb339384ce58c636581c82e01b8d67418e3091a1ba828027bf1a7b32948227b")]
    public void SettingsOffersUpdateForAugustDllAndClearsItAfterUpgrade(Architecture architecture, string august, string december)
    {
        var vm = new SettingsViewModel(new StubWindowService(), new FolderHelper());
        vm.SetInstalledLibMpvStatus(august, architecture);
        Assert.Equal(Se.Language.General.UpdateAvailable, vm.LibMpvStatus);
        Assert.Equal(Se.Language.General.Update, vm.LibMpvButtonText);

        vm.SetInstalledLibMpvStatus(december, architecture);
        Assert.Equal(Se.Language.General.Installed, vm.LibMpvStatus);
        Assert.Equal(Se.Language.General.Download, vm.LibMpvButtonText);

        vm.SetInstalledLibMpvStatus(new string('0', 64), architecture);
        Assert.Equal(Se.Language.General.Installed, vm.LibMpvStatus);
        Assert.Equal(Se.Language.General.Download, vm.LibMpvButtonText);
    }
}
