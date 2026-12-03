using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;

namespace UITests.Features.Main;

/// <summary>
/// The waveform draws from a cached list of rows that leaves reference-only rows out (#13449) and
/// is only rebuilt when membership can change. Typing into a reference-only row promotes it to a
/// working line (#13594), so the promotion has to rebuild that list - otherwise the new
/// translation never showed on the waveform and could not be dragged there (#17391).
/// </summary>
public class PromotedReferenceRowWaveformTests
{
    private static readonly FieldInfo BufferDirtyField =
        typeof(MainViewModel).GetField("_waveformSubtitleBufferDirty", BindingFlags.Instance | BindingFlags.NonPublic)!;

    [AvaloniaFact]
    public void PromotingReferenceOnlyRow_MarksWaveformBufferDirty()
    {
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
        try
        {
            var row = new SubtitleLineViewModel
            {
                OriginalText = "Hello world",
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(3),
                IsReferenceOnly = true,
            };
            vm.Subtitles.Add(row);

            BufferDirtyField.SetValue(vm, false);
            row.Text = "Hej verden";
            Assert.False((bool)BufferDirtyField.GetValue(vm)!); // text alone does not change membership

            row.IsReferenceOnly = false;

            Assert.True((bool)BufferDirtyField.GetValue(vm)!);
        }
        finally
        {
            window.Closing -= vm.OnClosing;
            window.Close();
        }
    }
}
