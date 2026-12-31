using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Logic.Config;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;
using Nikse.SubtitleEdit.Logic.UndoRedo;

namespace UITests.Features.Video.RemoveSwearWords;

public class SwearWordSubtitleEditorTests
{
    private static SubtitleLineViewModel Line(string text, int start = 0, int end = 3000) =>
        new(new Paragraph(text, start, end), null!);

    private static SwearWordItem Item(string word, int index, SwearWordAction action = SwearWordAction.Replace, string replacement = "heck") =>
        new(word, "", "", index, index, index, index + 0.8, action, replacement, _ => { });

    [AvaloniaTheory]
    [InlineData("<i>hell</i>o, hell!", "<i>hell</i>o, heck!")]
    [InlineData(@"s{\i1}hell{\i0}, hell!", @"s{\i1}hell{\i0}, heck!")]
    [InlineData(@"hello\N<i>hell</i>!", @"hello\N<i>heck</i>!")]
    [InlineData("hello<br />hell!", "hello<br />heck!")]
    [InlineData("hell<i>'s</i> hell", "hell<i>'s</i> heck")]
    public void FormattingDoesNotCreateWordBoundaries(string text, string expected)
    {
        var line = Line(text);
        Assert.Equal(1, SwearWordSubtitleEditor.Apply([line], [Item("hell", 0)]));
        Assert.Equal(expected, line.Text);
    }

    [AvaloniaFact]
    public void StylingInsideTheFirstOccurrenceDoesNotRedirectItsEditToTheSecond()
    {
        var line = Line("he<i>ll</i>, hell!");
        var second = Item("hell", 1);
        second.IsSelected = false;
        Assert.Equal(0, SwearWordSubtitleEditor.Apply([line], [Item("hell", 0), second]));
        Assert.Equal("he<i>ll</i>, hell!", line.Text);
    }

    [AvaloniaTheory]
    [InlineData("foda-se", "dane-se")]
    [InlineData("bin il-qaħba", "brikkun")]
    public void HyphenatedEntriesMatchAsWholeWords(string word, string replacement)
    {
        var line = Line($"<i>{word}</i>!");
        Assert.Equal(1, SwearWordSubtitleEditor.Apply([line], [Item(word, 0, replacement: replacement)]));
        Assert.Equal($"<i>{replacement}</i>!", line.Text);
    }

    [AvaloniaFact]
    public void OnlyTheSelectedOccurrenceChangesAndMarkupIsPreserved()
    {
        var line = Line(@"{\i1}<v Hell>shell, hell, <i>HELL</i>!");
        line.OriginalText = "hell";
        var first = Item("hell", 0);
        first.IsSelected = false;
        var count = SwearWordSubtitleEditor.Apply([line], [first, Item("hell", 1, replacement: "oh well")]);

        Assert.Equal(1, count);
        Assert.Equal(@"{\i1}<v Hell>shell, hell, <i>oh well</i>!", line.Text);
        Assert.Equal("hell", line.OriginalText);
    }

    [AvaloniaFact]
    public void MasksMuteBeepAndBlankReplacementWithoutReprocessingNewText()
    {
        var line = Line("Hell, damn, damn, damn!", 0, 4000);
        var count = SwearWordSubtitleEditor.Apply([line],
            [Item("hell", 0, replacement: "damn"), Item("damn", 1, SwearWordAction.Mute),
             Item("damn", 2, SwearWordAction.Beep), Item("damn", 3, replacement: " ")]);

        Assert.Equal(4, count);
        Assert.Equal("damn, ***, ***, ***!", line.Text);
    }

    [AvaloniaFact]
    public void OnlyEditsAnOverlappingWorkingCueAndSkipsManualRegions()
    {
        var reference = Line("hell");
        reference.IsReferenceOnly = true;
        var comment = Line("hell");
        comment.IsComment = true;
        var later = Line("hell", 800, 2000);
        var line = Line("What the\nhell’s that?");
        var manual = Item("that", -1);
        manual.SetTimes(0, 1);
        var count = SwearWordSubtitleEditor.Apply([reference, comment, later, line],
            [Item("hell", 0), Item("the hell's", 1, replacement: "on earth is"), manual]);

        Assert.Equal(1, count);
        Assert.Equal("What on earth is that?", line.Text);
        Assert.All(new[] { reference, comment, later }, p => Assert.Equal("hell", p.Text));
    }

    [AvaloniaFact]
    public void StartEarlierDoesNotExtendSubtitleMatchingIntoThePreviousCue()
    {
        using var vm = new RemoveSwearWordsViewModel(new StubWindowService(), new StubFileHelper());
        var saved = vm.StartEarlierMilliseconds;
        try
        {
            vm.StartEarlierMilliseconds = 500;
            vm.SetFoundItems(SwearWordListTests.Words("oh hell"), [new(1, 1, new SwearWord("hell", "heck", false))]);
            var item = Assert.Single(vm.Items);
            item.Action = SwearWordAction.Replace;
            var previous = Line("hell", 0, 1000);
            var current = Line("oh no", 1000, 2000);
            Assert.True(item.StartSeconds < 1);
            Assert.Equal(0, SwearWordSubtitleEditor.Apply([previous, current], vm.Items));
            Assert.Equal("hell", previous.Text);

            item.IsMovedByHand = true;
            item.SetTimes(0.5, 0.9);
            Assert.Equal(1, SwearWordSubtitleEditor.Apply([previous, current], vm.Items));
            Assert.Equal("heck", previous.Text);
        }
        finally
        {
            vm.StartEarlierMilliseconds = saved;
        }
    }

    [AvaloniaFact]
    public void RequiresLoadedTextOptInAndExplicitOk()
    {
        using var vm = new RemoveSwearWordsViewModel(new StubWindowService(), new StubFileHelper());
        vm.SetFoundItems(SwearWordListTests.Words("hell"), [new(0, 1, new SwearWord("hell", "heck", false))]);
        Assert.False(vm.UpdateSubtitleText);
        vm.UpdateSubtitleText = true;
        vm.OkCommand.Execute(null);
        Assert.False(vm.OkPressed);
        vm.HasLoadedSubtitle = true;
        vm.CancelCommand.Execute(null);
        Assert.False(vm.OkPressed);
        vm.Items[0].IsSelected = false;
        vm.OkCommand.Execute(null);
        Assert.False(vm.OkPressed);
        vm.Items[0].IsSelected = true;
        vm.OkCommand.Execute(null);
        Assert.True(vm.OkPressed);
    }

    [AvaloniaFact]
    public void CheckingUpdateTextShowsOkAndEnablesItForSelectedWords()
    {
        using var vm = new RemoveSwearWordsViewModel(new StubWindowService(), new StubFileHelper());
        vm.Initialize(Path.Combine(Path.GetTempPath(), "no-such-video.mp4"), -1, null, hasLoadedSubtitle: true);
        var window = new RemoveSwearWordsWindow(vm);
        window.Show();
        try
        {
            var check = window.GetLogicalDescendants().OfType<CheckBox>()
                .Single(c => Equals(c.Content, Se.Language.Video.RemoveSwearWords.UpdateSubtitleText));
            var ok = window.GetLogicalDescendants().OfType<Button>().Single(b => b.Command == vm.OkCommand);
            Assert.True(check.IsVisible);
            Assert.False(ok.IsVisible);
            check.IsChecked = true;
            Assert.True(ok.IsVisible);
            Assert.False(ok.IsEnabled);
            vm.SetFoundItems(SwearWordListTests.Words("hell"), [new(0, 1, new SwearWord("hell", "heck", false))]);
            Assert.True(ok.IsEnabled);
            ok.Command!.Execute(null);
            Assert.True(vm.OkPressed);
            Assert.False(window.IsVisible);
        }
        finally
        {
            if (window.IsVisible)
            {
                window.Close();
            }
        }
    }

    [AvaloniaFact]
    public void TextChangesAreOneUndoStepAndNoMatchAddsNone()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        var undo = new UndoRedoManager();
        services.AddSingleton<IUndoRedoManager>(undo);
        Locator.Services = services.BuildServiceProvider();
        var window = new Window { Width = 1200, Height = 800 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var vm = (MainViewModel)view.DataContext!;
        window.SuppressSaveChangesPromptOnClose(vm);
        try
        {
            vm.Subtitles.Add(Line("hell!", 0, 900));
            vm.Subtitles.Add(Line("oh hell", 1000, 2000));
            undo.Reset();
            undo.Do(vm.MakeUndoRedoObject("loaded"));
            vm.ApplySwearWordSubtitleEdits([Item("hello", 0)]);
            Assert.Equal(1, undo.UndoCount);

            vm.ApplySwearWordSubtitleEdits([Item("hell", 0), Item("hell", 1)]);
            Assert.Equal(2, undo.UndoCount);
            Assert.Equal(new[] { "heck!", "oh heck" }, vm.Subtitles.Select(p => p.Text));
            vm.UndoCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { "hell!", "oh hell" }, vm.Subtitles.Select(p => p.Text));
            vm.RedoCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { "heck!", "oh heck" }, vm.Subtitles.Select(p => p.Text));
        }
        finally
        {
            window.Close();
        }
    }
}
