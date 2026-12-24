using System.Reflection;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Sync.ChangeFrameRate;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.UndoRedo;

namespace UITests.Features.Main;

public class EbuFrameRateTests
{
    [AvaloniaTheory]
    [InlineData(23.976, 25, "STL23.01", "STL25.01", 24)]
    [InlineData(25, 30, "STL25.01", "STL30.01", 25)]
    public async Task ChangeFrameRate_SavesHeaderAndFramesTogether(double from, double to, string source, string target, int frame)
    {
        using var layout = new MainLayoutScope();
        using var settings = new SettingsScope("General.CurrentFrameRate", "General.UseFrameMode",
            "Synchronization.ChangeFrameRateFrom", "Synchronization.ChangeFrameRateTo");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();
        var window = new Window { Width = 1200, Height = 800 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var vm = (MainViewModel)view.DataContext!;
        window.SuppressSaveChangesPromptOnClose(vm);
        var undo = (IUndoRedoManager)typeof(MainViewModel).GetField("_undoRedoManager", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(vm)!;
        var previousHelper = Ebu.EbuUiHelper;
        try
        {
            vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f is Ebu);
            vm.Subtitles.Clear();
            vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph("Test", 1000, 3000), null!) { Number = 1 });
            var header = new Ebu.EbuGeneralSubtitleInformation
            {
                DiskFormatCode = source,
                OriginalProgrammeTitle = "Broadcast test".PadRight(32),
            }.ToString();
            vm.GetUpdateSubtitle().Header = header;
            var helper = new UiEbuSaveHelper();
            helper.SetFrameRate(header, from);
            Ebu.EbuUiHelper = helper;
            vm.CommitTypedFrameRate(from.ToString(System.Globalization.CultureInfo.InvariantCulture));
            undo.Reset();
            undo.SetupChangeDetection(vm, TimeSpan.FromHours(1));
            undo.Do(vm.MakeUndoRedoObject("Before conversion"));
            undo.StartChangeDetection();

            var task = vm.ShowSyncChangeFrameRateCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(window.OwnedWindows.OfType<ChangeFrameRateWindow>());
            var options = (ChangeFrameRateViewModel)dialog.DataContext!;
            options.SelectedFromFrameRate = from;
            options.SelectedToFrameRate = to;
            options.OkCommand.Execute(null);
            await task;
            undo.CheckForChanges(null);

            var expected = header[..3] + target + header[11..];
            Assert.Equal(expected, vm.GetSaveSubtitle().Header);
            Assert.Equal(to, Se.Settings.General.CurrentFrameRate);
            using var stream = new MemoryStream();
            Assert.True(new Ebu().Save("test.stl", stream, vm.GetSaveSubtitle(), batchMode: true));
            var bytes = stream.ToArray();
            Assert.Equal(target, Encoding.ASCII.GetString(bytes, 3, 8));
            Assert.Equal(frame, bytes[1024 + 8]);
            var reopened = new Subtitle();
            new Ebu().LoadSubtitle(reopened, bytes);
            Assert.Equal(to, Ebu.ReadHeader(bytes).FrameRate);
            Assert.Equal("Test", Assert.Single(reopened.Paragraphs).Text);

            vm.UndoCommand.Execute(null);
            Assert.Equal(header, vm.GetUpdateSubtitle().Header);
            Assert.Equal(TimeSpan.FromSeconds(1), vm.Subtitles[0].StartTime);
            vm.RedoCommand.Execute(null);
            Assert.Equal(expected, vm.GetUpdateSubtitle().Header);
            Assert.Equal(to, Se.Settings.General.CurrentFrameRate);
        }
        finally
        {
            Ebu.EbuUiHelper = previousHelper;
            undo.Dispose();
            foreach (var owned in window.OwnedWindows.ToArray()) owned.Close();
            window.Close();
        }
    }
}
