using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Ytt;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Ytt;

/// <summary>
/// Drives the YouTube timed text styles window headless, built like in production, so the
/// bindings and the header rewrite are exercised.
/// </summary>
public class YttStylesWindowTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }

        _windows.Clear();
        YttPenLookup.Clear();
    }

    private static Subtitle MakeSubtitle()
    {
        var head = new YttHead();
        head.Pens.Add(new YttPen { Id = 0 });
        head.Pens.Add(new YttPen { Id = 1, Italic = true, ForeColor = "#FF0000", ForeOpacity = 254 });
        head.Pens.Add(new YttPen { Id = 2, Size = 200, EdgeType = 3 });
        head.WindowPositions.Add(new YttWindowPosition { Id = 1, AnchorPoint = 1, Horizontal = 50, Vertical = 0 });
        head.WindowStyles.Add(new YttWindowStyle { Id = 1, Justify = 2 });
        var subtitle = new Subtitle { Header = head.ToHeader() };
        subtitle.Paragraphs.Add(new Paragraph("Hi <s p=\"1\">there</s>", 1000, 2000) { Region = "1" });
        subtitle.Paragraphs.Add(new Paragraph("Line pen", 3000, 4000) { Style = "2", Effect = "1" });
        return subtitle;
    }

    private YttStylesViewModel ShowWindow(Subtitle subtitle)
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        var vm = services.BuildServiceProvider().GetRequiredService<YttStylesViewModel>();
        var window = new YttStylesWindow(vm);
        _windows.Add(window);
        window.Show();
        vm.Initialize(subtitle, "test.ytt", null);
        Dispatcher.UIThread.RunJobs();
        return vm;
    }

    private static MenuItem Find(TableView grid, string header)
    {
        var menu = Assert.IsType<MenuFlyout>(grid.ContextFlyout);
        return Assert.Single(menu.Items.OfType<MenuItem>(), item => Equals(item.Header, header));
    }

    private static Subtitle MakeThreeEntriesPerTab()
    {
        var subtitle = MakeSubtitle();
        var head = YttHead.Parse(subtitle.Header);
        head.GetPen(2)!.Name = "Destination";
        head.Pens.Add(new YttPen { Id = 3, Name = "Source", Bold = false, Underline = true, Size = 100,
            ForeColor = "#123456", ForeOpacity = 90, BackColor = "#654321", BackOpacity = 110,
            EdgeType = 3, EdgeColor = "#ABCDEF", FontStyle = 4, Offset = 1, Ruby = 2 });
        head.WindowPositions.Add(new YttWindowPosition { Id = 2 });
        head.WindowPositions.Add(new YttWindowPosition { Id = 3, AnchorPoint = 8, Horizontal = 65, Vertical = 81 });
        head.WindowStyles.Add(new YttWindowStyle { Id = 2 });
        head.WindowStyles.Add(new YttWindowStyle { Id = 3, Justify = 1, PrintDirection = 3, ScrollDirection = 1, WindowOpacity = 94 });
        subtitle.Header = head.ToHeader();
        return subtitle;
    }

    [AvaloniaFact]
    public void FormattingMenus_PasteSnapshotsWithinEachTabAndKeepReferencesOnSave()
    {
        var subtitle = MakeThreeEntriesPerTab();
        var original = YttHead.Parse(subtitle.Header);
        var vm = ShowWindow(subtitle);
        var grids = new[] { vm.PenGrid!, vm.PositionGrid!, vm.WindowStyleGrid! };
        for (var tab = 0; tab < grids.Length; tab++)
        {
            vm.SelectedTabIndex = tab;
            Dispatcher.UIThread.RunJobs();
            var grid = grids[tab];
            grid.SelectedIndex = 2;
            var copy = Find(grid, Se.Language.Assa.CopyFormatting);
            var paste = Find(grid, Se.Language.Assa.PasteFormatting);
            Assert.False(paste.Command!.CanExecute(paste.CommandParameter));
            Assert.True(copy.Command!.CanExecute(copy.CommandParameter));
            copy.Command.Execute(copy.CommandParameter);
        }

        vm.Pens[2].ForeOpacity = 42;
        vm.Positions[2].Vertical = 42;
        vm.WindowStyles[2].WindowOpacity = 42;
        for (var tab = 0; tab < grids.Length; tab++)
        {
            vm.SelectedTabIndex = tab;
            Dispatcher.UIThread.RunJobs();
            var grid = grids[tab];
            grid.SelectedIndex = 0;
            grid.SelectedItems!.Add(grid.Items[1]);
            var copy = Find(grid, Se.Language.Assa.CopyFormatting);
            var paste = Find(grid, Se.Language.Assa.PasteFormatting);
            Assert.False(copy.Command!.CanExecute(copy.CommandParameter));
            Assert.True(paste.Command!.CanExecute(paste.CommandParameter));
            paste.Command.Execute(paste.CommandParameter);
        }

        Assert.Equal(1, vm.Pens[0].UsageCount);
        Assert.Equal(1, vm.Positions[0].UsageCount);
        Assert.Equal(1, vm.WindowStyles[0].UsageCount);
        vm.OkCommand.Execute(null);
        var saved = YttHead.Parse(vm.Header);
        foreach (var id in new[] { 1, 2 })
        {
            Assert.True(original.GetPen(3)!.HasSameFormatting(saved.GetPen(id), compareName: false));
            Assert.True(original.GetWindowPosition(3)!.HasSamePosition(saved.GetWindowPosition(id)));
            Assert.True(original.GetWindowStyle(3)!.HasSameStyle(saved.GetWindowStyle(id)));
        }

        Assert.Equal("Destination", saved.GetPen(2)!.Name);
        Assert.Null(saved.GetPen(1)!.Name);
        Assert.Equal("Hi <s p=\"1\">there</s>", subtitle.Paragraphs[0].Text);
        Assert.Equal("1", subtitle.Paragraphs[0].Region);
        Assert.Equal("2", subtitle.Paragraphs[1].Style);
        Assert.Equal("1", subtitle.Paragraphs[1].Effect);
    }

    [AvaloniaFact]
    public void DuplicateShortcut_CopiesMultipleRowsOnlyInTheFocusedTab()
    {
        var vm = ShowWindow(MakeThreeEntriesPerTab());
        var window = vm.Window!;
        var grids = new[] { vm.PenGrid!, vm.PositionGrid!, vm.WindowStyleGrid! };
        for (var tab = 0; tab < grids.Length; tab++)
        {
            vm.SelectedTabIndex = tab;
            Dispatcher.UIThread.RunJobs();
            var grid = grids[tab];
            var duplicate = Find(grid, Se.Language.General.Duplicate);
            Assert.Same(vm.DuplicateCommand, duplicate.Command);
            Assert.Equal(Key.D, duplicate.InputGesture?.Key);
            var row = Assert.IsAssignableFrom<Visual>(grid.ContainerFromIndex(0));
            var point = row.TranslatePoint(new Point(20, row.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            grid.SelectedItems!.Add(grid.Items[1]);
            window.KeyPressQwerty(PhysicalKey.D, OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(5, grid.Items.Count);
        }

        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, vm.Pens.Select(p => p.Id));
        Assert.Equal("Destination (" + Se.Language.General.Copy + ")", vm.Pens[4].Name);
        Assert.Equal(0, vm.Pens[4].UsageCount);
        Assert.Equal(5, vm.SelectedPosition!.Id);
        Assert.Equal(5, vm.SelectedWindowStyle!.Id);
        Assert.True(vm.Positions[0].ToWindowPosition().HasSamePosition(vm.Positions[3].ToWindowPosition()));
        Assert.True(vm.WindowStyles[0].ToWindowStyle().HasSameStyle(vm.WindowStyles[3].ToWindowStyle()));
    }

    [AvaloniaFact]
    public void LoadsEntriesWithoutPlaceholderAndCountsUsages()
    {
        var vm = ShowWindow(MakeSubtitle());

        Assert.Equal(new[] { 1, 2 }, vm.Pens.Select(p => p.Id));
        Assert.Equal(1, vm.Pens[0].UsageCount);
        Assert.Equal(1, vm.Pens[1].UsageCount);
        Assert.Single(vm.Positions);
        Assert.Equal(1, vm.Positions[0].UsageCount);
        Assert.Single(vm.WindowStyles);
        Assert.Equal(1, vm.WindowStyles[0].UsageCount);
        Assert.True(vm.Pens[0].Italic);
        Assert.Equal(Color.Parse("#FF0000"), vm.Pens[0].ForeColor);
        Assert.Equal("Shown at 125% on YouTube", vm.Pens[1].RealSizeText);
    }

    [AvaloniaFact]
    public void OkWritesEditsNewEntriesAndKeepsPlaceholder()
    {
        var vm = ShowWindow(MakeSubtitle());

        vm.SelectedPen = vm.Pens[0];
        vm.Pens[0].Bold = true;
        vm.SelectedTabIndex = YttStylesViewModel.TabPens;
        vm.NewCommand.Execute(null);
        vm.SelectedTabIndex = YttStylesViewModel.TabPositions;
        vm.Positions[0].AnchorPointIndex = 8;
        vm.OkCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(vm.OkPressed);
        var head = YttHead.Parse(vm.Header);
        Assert.NotNull(head.GetPen(0));
        Assert.True(head.GetPen(1)!.Bold);
        Assert.True(head.GetPen(1)!.Italic);
        Assert.NotNull(head.GetPen(3)); // the new pen gets the next free id
        Assert.Equal(8, head.GetWindowPosition(1)!.AnchorPoint);
    }

    [AvaloniaFact]
    public void DeletedIdIsNotReused()
    {
        var vm = ShowWindow(MakeSubtitle());

        vm.SelectedTabIndex = YttStylesViewModel.TabPens;
        vm.SelectedPen = vm.Pens[1];
        vm.DeleteCommand.Execute(null);
        vm.NewCommand.Execute(null);

        Assert.Equal(new[] { 1, 3 }, vm.Pens.Select(p => p.Id));
    }

    [AvaloniaFact]
    public void PreviewRendersAtReferenceSize()
    {
        using var bitmap = YttStylesViewModel.RenderPreview(new YttPen { EdgeType = 3, Size = 200 }, new YttWindowPosition(), "Preview");

        Assert.Equal(1280, bitmap.Width);
        Assert.Equal(720, bitmap.Height);
    }

    [AvaloniaFact]
    public void TokenizerColorsPenIdWithPenColor()
    {
        YttPenLookup.SetHeader(MakeSubtitle().Header);
        const string text = "Hi <s p=\"1\">there</s>";

        var ranges = SubtitleSyntaxTokenizer.Tokenize(text);
        var start = text.IndexOf("1\"", StringComparison.Ordinal);
        var range = ranges.Single(r => r.Start == start);

        Assert.Equal(Color.FromRgb(255, 0, 0), range.Color);
    }

    [AvaloniaFact]
    public void DuplicateOfANamedPenNumbersTheCopies()
    {
        var vm = ShowWindow(MakeSubtitle());
        vm.SelectedTabIndex = YttStylesViewModel.TabPens;
        vm.SelectedPen = vm.Pens.Single(p => p.Id == 1);
        vm.SelectedPen.Name = "Alice";

        vm.DuplicateCommand.Execute(null);
        var copy = vm.SelectedPen!;
        vm.DuplicateCommand.Execute(null);
        var copyOfCopy = vm.SelectedPen!;
        vm.SelectedPen = vm.Pens.Single(p => p.Id == 2);
        vm.DuplicateCommand.Execute(null);

        var copyText = Nikse.SubtitleEdit.Logic.Config.Se.Language.General.Copy;
        Assert.Equal("Alice (" + copyText + ")", copy.Name);
        Assert.Equal("Alice (" + copyText + " 2)", copyOfCopy.Name);
        Assert.Equal(string.Empty, vm.SelectedPen!.Name);
    }

    [AvaloniaFact]
    public void MenuHeaderKeepsUnderscoresInPenNames()
    {
        var display = new YttPenDisplay(new YttPen { Id = 3, Name = "Mr_Smith" });

        Assert.Contains("Mr__Smith", display.MenuHeader);
    }
}
