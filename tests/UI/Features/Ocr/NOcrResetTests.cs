using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Features.Ocr.NOcr;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Initializers;
using Nikse.SubtitleEdit.UiLogic.Ocr;

namespace UITests.Features.Ocr;

public class NOcrResetTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("nocr-reset-");

    public void Dispose() => _folder.Delete(true);

    private NOcrDb CreateDatabase(string name)
    {
        var db = new NOcrDb(Path.Combine(_folder.FullName, name + ".nocr"));
        db.Save();
        return db;
    }

    private static NOcrSettingsWindow Open(NOcrDb db)
    {
        var vm = new NOcrSettingsViewModel();
        vm.Initialize(db);
        var window = new NOcrSettingsWindow(vm);
        window.Show();
        return window;
    }

    private static Button? ResetButton(Window window) =>
        window.GetLogicalDescendants().OfType<Button>().SingleOrDefault(b =>
            b.Command == ((NOcrSettingsViewModel)window.DataContext!).ResetCommand);

    [AvaloniaFact]
    public void CustomDatabaseHasNoResetAction()
    {
        var db = CreateDatabase("Latin-custom");
        var window = Open(db);
        try
        {
            Assert.Null(ResetButton(window));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("Latin")]
    [InlineData("Cyrillic")]
    public async Task ResetBacksUpModifiedDatabaseAndDisablesActionForShippedCopy(string name)
    {
        var db = CreateDatabase(name);
        var original = File.ReadAllBytes(db.FileName);
        var window = Open(db);
        var vm = (NOcrSettingsViewModel)window.DataContext!;
        try
        {
            Assert.True(ResetButton(window)!.IsEnabled);
            var prompt = vm.ResetCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(window.OwnedWindows.OfType<MessageBox>());
            dialog.Close(MessageBoxResult.Custom1);
            await prompt;
        }
        finally
        {
            window.Close();
        }

        Assert.NotNull(vm.ResetBackupPath);
        var backup = vm.ResetBackupPath;
        Assert.StartsWith(name + "-backup-", Path.GetFileName(backup));
        var restored = OcrInitializer.ResetNOcrDatabase(db.FileName, backup);
        Assert.True(restored.TotalCharacterCount > 0);
        Assert.Equal(db.FileName, restored.FileName);
        Assert.Equal(original, File.ReadAllBytes(backup));
        Assert.Contains(Path.GetFileNameWithoutExtension(backup), NOcrDb.GetDatabases(_folder.FullName));
        Assert.Null(OcrInitializer.IsShippedNOcrDatabaseModified(backup));
        Assert.Contains(name + ".nocr\t", File.ReadAllText(Path.Combine(_folder.FullName, "shipped-hashes.txt")));

        var reopened = Open(restored);
        try
        {
            var button = ResetButton(reopened)!;
            Assert.False(button.IsEnabled);
            Assert.True(ToolTip.GetShowOnDisabled(button));
            Assert.Equal(Se.Language.Ocr.NOcrAlreadyShipped, ToolTip.GetTip(button));
        }
        finally
        {
            reopened.Close();
        }
    }

    [AvaloniaFact]
    public async Task CancelLeavesTheDatabaseAlone()
    {
        var db = CreateDatabase("Latin");
        var window = Open(db);
        try
        {
            var vm = (NOcrSettingsViewModel)window.DataContext!;
            var prompt = vm.ResetCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Single(window.OwnedWindows.OfType<MessageBox>()).Close(MessageBoxResult.Cancel);
            await prompt;
            Assert.Null(vm.ResetBackupPath);
            Assert.True(window.IsVisible);
            Assert.Single(_folder.GetFiles());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task BackupIncludesPendingTrainingAndNoLateSaveReplacesTheReset()
    {
        var db = CreateDatabase("Latin");
        var history = new NOcrAddHistoryManager();
        db.Add(new NOcrChar("a") { Width = 5, Height = 10 });
        history.SaveInBackground(db);
        db.Add(new NOcrChar("b") { Width = 5, Height = 10 });
        history.SaveInBackground(db);
        await history.PendingSave;

        var backup = Path.Combine(_folder.FullName, "backup.nocr");
        OcrInitializer.ResetNOcrDatabase(db.FileName, backup);
        Assert.Equal(2, new NOcrDb(backup).TotalCharacterCount);
        Assert.False(OcrInitializer.IsShippedNOcrDatabaseModified(db.FileName));
    }

    [AvaloniaFact]
    public void BackupCollisionPreservesBothFiles()
    {
        var db = CreateDatabase("Latin");
        var original = File.ReadAllBytes(db.FileName);
        var backup = Path.Combine(_folder.FullName, "existing.nocr");
        File.WriteAllText(backup, "existing backup");
        Assert.Throws<IOException>(() => OcrInitializer.ResetNOcrDatabase(db.FileName, backup));
        Assert.Equal(original, File.ReadAllBytes(db.FileName));
        Assert.Equal("existing backup", File.ReadAllText(backup));
        Assert.Equal(2, _folder.GetFiles().Length);
    }
}
