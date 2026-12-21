using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Assa;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Assa;

/// <summary>
/// The saved styles grid starts with its first row selected, but the view model never got that
/// selection: clicking the row only raised GotFocus, and the editor showed nothing to edit.
/// </summary>
public class AssaStylesFirstSavedStyleTests
{
    [AvaloniaFact]
    public void ClickingTheFirstSavedStyle_OpensItInTheEditor()
    {
        var saved = Se.Settings.Assa.StoredStyles.ToList();
        Se.Settings.Assa.StoredStyles.Clear();
        var first = SeAssaStyle.MakeStorageDefault();
        first.Name = "SavedA";
        var second = SeAssaStyle.MakeStorageDefault();
        second.Name = "SavedB";
        second.IsDefault = false;
        Se.Settings.Assa.StoredStyles.Add(first);
        Se.Settings.Assa.StoredStyles.Add(second);
        try
        {
            var vm = new AssaStylesViewModel(new FileHelper(), new StubWindowService());
            var subtitle = new Subtitle { Header = AdvancedSubStationAlpha.DefaultHeader };
            subtitle.Paragraphs.Add(new Paragraph("x", 0, 1000) { Extra = "Default" });
            vm.Initialize(subtitle, new AdvancedSubStationAlpha(), "a.ass", "Default", null);
            var window = new AssaStylesWindow(vm) { Width = 1300, Height = 850 };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var grid = vm.StorageStyleGrid;
            var container = (Visual?)grid.ContainerFromItem(vm.StorageStylesView.First(s => s.Name == "SavedA"));
            Assert.NotNull(container);
            var point = container!.TranslatePoint(new Point(container.Bounds.Width / 2, container.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("SavedA", vm.CurrentStyle?.Name);
            Assert.Equal(Se.Language.Assa.StyleLibrary, vm.CurrentTitle);
            window.Close();
        }
        finally
        {
            Se.Settings.Assa.StoredStyles.Clear();
            Se.Settings.Assa.StoredStyles.AddRange(saved);
        }
    }

    [AvaloniaFact]
    public void NarrowLibrary_ShowsImportAndLeavesRoomForStyles()
    {
        var previousWidth = Se.Settings.Assa.StylesListsWidth;
        Se.Settings.Assa.StylesListsWidth = (int)StylesDialogHelper.MinListsWidth;
        var vm = new AssaStylesViewModel(new FileHelper(), new StubWindowService());
        vm.Initialize(new Subtitle { Header = AdvancedSubStationAlpha.DefaultHeader }, new AdvancedSubStationAlpha(), "a.ass", "Default", null);
        var window = new AssaStylesWindow(vm) { Width = 1050, Height = 600 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var import = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => b.Command == vm.StorageImportCommand);
            var icon = Assert.IsType<Optris.Icons.Avalonia.Icon>(import.Content);
            Assert.Equal("fa-solid fa-file-import", icon.Value);
            Assert.Equal(Se.Language.Assa.ImportStyles, Avalonia.Automation.AutomationProperties.GetName(import));
            Assert.True(import.IsEffectivelyVisible);
            var position = import.TranslatePoint(default, window)!.Value;
            Assert.InRange(position.X + import.Bounds.Width, 1, StylesDialogHelper.MinListsWidth);
            Assert.True(vm.StorageStyleGrid.Bounds.Height >= 60);
        }
        finally
        {
            window.Close();
            Se.Settings.Assa.StylesListsWidth = previousWidth;
        }
    }
}
