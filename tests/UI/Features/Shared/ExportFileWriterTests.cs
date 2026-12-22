using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Shared;

namespace UITests.Features.Shared;

public class ExportFileWriterTests
{
    [AvaloniaFact]
    public async Task WritesFile_ReturnsTrue()
    {
        var fileName = Path.Combine(Path.GetTempPath(), "se-export-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            Assert.True(await ExportFileWriter.TryWriteAsync(null, fileName, () => File.WriteAllTextAsync(fileName, "x")));
            Assert.Equal("x", File.ReadAllText(fileName));
        }
        finally
        {
            File.Delete(fileName);
        }
    }

    [AvaloniaFact]
    public async Task FailedWrite_ShowsTheError_AndReturnsFalse()
    {
        // The folder does not exist, so the write itself fails.
        var fileName = Path.Combine(Path.GetTempPath(), "se-missing-" + Guid.NewGuid().ToString("N"), "a.txt");
        var owner = new Window();
        owner.Show();
        try
        {
            var task = ExportFileWriter.TryWriteAsync(owner, fileName, () => File.WriteAllTextAsync(fileName, "x"));
            for (var i = 0; i < 200 && owner.OwnedWindows.Count == 0; i++)
            {
                await Task.Delay(10);
                Dispatcher.UIThread.RunJobs();
            }

            var messageBox = Assert.IsType<MessageBox>(Assert.Single(owner.OwnedWindows));
            Assert.False(task.IsCompleted);
            messageBox.Close();
            Assert.False(await task);
        }
        finally
        {
            owner.Close();
        }
    }
}
