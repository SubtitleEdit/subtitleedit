using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Features.Edit.Replace;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Edit;

/// <summary>
/// "Save as rule" in the Replace window adds the replacement to the multiple replace rules (#16221).
/// </summary>
public class ReplaceWindowSaveAsRuleTests : IDisposable
{
    private readonly SeEditMultipleReplace _before = Se.Settings.Edit.MultipleReplace;
    private readonly bool _wholeWordBefore = Se.Settings.Edit.Find.FindWholeWords;
    private readonly string _searchTypeBefore = Se.Settings.Edit.Find.FindSearchType;

    public ReplaceWindowSaveAsRuleTests()
    {
        Se.Settings.Edit.MultipleReplace = new SeEditMultipleReplace
        {
            LastCategory = "Names",
            Categories =
            [
                new SeEditMultipleReplace.MultipleReplaceCategory { Name = "Typos", IsActive = true },
                new SeEditMultipleReplace.MultipleReplaceCategory { Name = "Names", IsActive = true },
            ],
        };
    }

    public void Dispose()
    {
        Se.Settings.Edit.MultipleReplace = _before;
        Se.Settings.Edit.Find.FindWholeWords = _wholeWordBefore;
        Se.Settings.Edit.Find.FindSearchType = _searchTypeBefore;
    }

    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private static List<MultipleReplaceRule> Rules(string category)
    {
        return Se.Settings.Edit.MultipleReplace.Categories.Single(p => p.Name == category).Rules;
    }

    private static ReplaceViewModel MakeViewModel(string find, string replaceWith, FindService.FindMode mode = FindService.FindMode.CaseInsensitive, bool wholeWord = false)
    {
        return new ReplaceViewModel { SearchText = find, ReplaceText = replaceWith, FindMode = mode, WholeWord = wholeWord };
    }

    [AvaloniaFact]
    public async Task ReplaceAll_AddsTheRuleToTheLastUsedCategory()
    {
        var vm = MakeViewModel("Jon", "John", FindService.FindMode.CaseSensitive, wholeWord: true);
        vm.SaveAsRule = true;
        Assert.Equal(["Typos", "Names"], vm.RuleCategories);

        await vm.ReplaceAllCommand.ExecuteAsync(null);

        Assert.Empty(Rules("Typos"));
        var rule = Assert.Single(Rules("Names"));
        Assert.Equal("Jon", rule.Find);
        Assert.Equal("John", rule.ReplaceWith);
        Assert.Equal(MultipleReplaceType.CaseSensitive, rule.Type);
        Assert.True(rule.WholeWord);
        Assert.True(rule.Active);
    }

    [AvaloniaFact]
    public async Task Replace_AddsTheRuleOnce_ToThePickedCategory()
    {
        var vm = MakeViewModel("teh", "the");
        vm.SaveAsRule = true;
        vm.SelectedRuleCategory = "Typos";

        await vm.ReplaceCommand.ExecuteAsync(null);
        await vm.ReplaceCommand.ExecuteAsync(null);
        await vm.ReplaceAllCommand.ExecuteAsync(null);

        Assert.Single(Rules("Typos"));
        Assert.Empty(Rules("Names"));
    }

    [AvaloniaFact]
    public async Task NothingIsAdded_WhenOff_OrForFindNext_OrWithoutSearchText()
    {
        var vm = MakeViewModel("teh", "the");
        await vm.ReplaceAllCommand.ExecuteAsync(null);

        vm.SaveAsRule = true;
        await vm.FindNextCommand.ExecuteAsync(null);

        vm.SearchText = string.Empty;
        await vm.ReplaceAllCommand.ExecuteAsync(null);

        Assert.Empty(Rules("Typos"));
        Assert.Empty(Rules("Names"));
    }

    [AvaloniaFact]
    public async Task WithoutCategories_TheDefaultOneIsCreated()
    {
        Se.Settings.Edit.MultipleReplace = new SeEditMultipleReplace();
        var vm = MakeViewModel("teh", "the");
        vm.SaveAsRule = true;

        await vm.ReplaceAllCommand.ExecuteAsync(null);

        var category = Assert.Single(Se.Settings.Edit.MultipleReplace.Categories);
        Assert.Equal(Se.Language.General.Default, category.Name);
        Assert.True(category.IsActive);
        Assert.Single(category.Rules);
    }

    [AvaloniaTheory]
    [InlineData("^- ", "- Hi.\n- Hello.")]
    [InlineData(@"\.$", "- Hi.\n- Hello.")]
    [InlineData(@"[^a-z]\^", "a-^b")]
    [InlineData(@"\bHi\b", "- Hi.\n- Hello.")]
    public async Task RegexRule_ReplacesTheSameAsTheReplaceWindow(string find, string text)
    {
        var vm = MakeViewModel(find, "#", FindService.FindMode.RegularExpression);
        vm.SaveAsRule = true;
        await vm.ReplaceAllCommand.ExecuteAsync(null);

        var lines = new List<string> { text };
        var service = new FindService();
        service.Initialize(lines, 0, false, FindService.FindMode.RegularExpression);
        service.ReplaceAll(find, "#");

        var subtitle = new Subtitle([new Paragraph(text, 0, 1000)]);
        new MultipleReplaceApplier("test").Apply(subtitle);

        Assert.NotEqual(text, lines[0]);
        Assert.Equal(lines[0], subtitle.Paragraphs[0].Text.Replace("\r\n", "\n"));
    }

    [AvaloniaFact]
    public async Task RuleAddedWhileMultipleReplaceIsOpen_IsKept()
    {
        Se.Settings.Edit.MultipleReplace.Categories[0].Rules.Add(new MultipleReplaceRule { Find = "adn", ReplaceWith = "and", Active = true });
        Se.Settings.Edit.MultipleReplace.Categories[0].Rules.Add(new MultipleReplaceRule { Find = "wich", ReplaceWith = "which", Active = true });
        var multipleReplace = new MultipleReplaceViewModel(new WindowService(new NullServiceProvider()), new FileHelper());
        multipleReplace.Nodes[0].SubNodes!.RemoveAt(0);

        var vm = MakeViewModel("teh", "the");
        vm.SaveAsRule = true;
        vm.SelectedRuleCategory = "Typos";
        await vm.ReplaceAllCommand.ExecuteAsync(null);
        multipleReplace.OnClosing();

        Assert.Equal(["wich", "teh"], Rules("Typos").Select(p => p.Find));
    }

    [AvaloniaFact]
    public async Task InvalidRegex_IsNotSaved()
    {
        var vm = MakeViewModel("(", "x", FindService.FindMode.RegularExpression);
        vm.SaveAsRule = true;

        await vm.ReplaceAllCommand.ExecuteAsync(null);

        Assert.Empty(Rules("Names"));
    }

    [AvaloniaFact]
    public void CategoryPicker_IsOnlyShownWithTheSwitchOn()
    {
        var vm = new ReplaceViewModel();
        var window = new ReplaceWindow(vm);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var comboBox = window.GetLogicalDescendants().OfType<ComboBox>().Single(c => ReferenceEquals(c.ItemsSource, vm.RuleCategories));
            Assert.False(comboBox.IsEffectivelyVisible);

            vm.SaveAsRule = true;
            Dispatcher.UIThread.RunJobs();

            Assert.True(comboBox.IsEffectivelyVisible);
            Assert.Equal("Names", comboBox.SelectedItem);
        }
        finally
        {
            window.Close();
        }
    }
}
