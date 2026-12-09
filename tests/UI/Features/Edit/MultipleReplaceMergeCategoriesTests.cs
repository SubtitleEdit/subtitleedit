using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Features.Edit;

/// <summary>
/// Merging categories, merge-on-import and removing duplicate rules - importing SE 4 rules from
/// several files left "Default", "Untitled", "Untitled-1"... with the same rules in each (#17465).
/// </summary>
public class MultipleReplaceMergeCategoriesTests
{
    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private static MultipleReplaceViewModel BuildViewModel(params RuleTreeNode[] categories)
    {
        var vm = new MultipleReplaceViewModel(new WindowService(new NullServiceProvider()), new FileHelper());
        vm.Nodes.Clear();
        foreach (var category in categories)
        {
            vm.Nodes.Add(category);
        }

        return vm;
    }

    private static RuleTreeNode Category(string name, params string[] finds)
    {
        var category = new RuleTreeNode(true) { CategoryName = name };
        foreach (var find in finds)
        {
            category.SubNodes!.Add(Rule(find, category));
        }

        return category;
    }

    private static RuleTreeNode Rule(string find, RuleTreeNode? parent = null) =>
        new(false) { Find = find, ReplaceWith = find.ToUpperInvariant(), Type = MultipleReplaceType.CaseSensitive, Parent = parent };

    private static string Rules(RuleTreeNode category) =>
        string.Join(",", category.SubNodes!.Select(n => n.Find));

    [AvaloniaFact]
    public void MergeCategoryInto_AppendsRulesSkipsDuplicatesAndRemovesSource()
    {
        var a = Category("Untitled", "a", "b");
        var b = Category("Untitled-1", "b", "c", "a", "d");
        var vm = BuildViewModel(a, b);

        var counts = vm.MergeCategoryInto(b, a);

        Assert.Equal((2, 2), counts);
        Assert.Equal("a,b,c,d", Rules(a));
        Assert.Single(vm.Nodes);
        Assert.Same(a, vm.SelectedCategory);
        Assert.All(a.SubNodes!, r => Assert.Same(a, r.Parent));
    }

    [AvaloniaFact]
    public void MergeCategoryInto_SameCategory_DoesNothing()
    {
        var a = Category("A", "a");
        var vm = BuildViewModel(a);

        Assert.Equal((0, 0), vm.MergeCategoryInto(a, a));
        Assert.Single(vm.Nodes);
        Assert.Equal("a", Rules(a));
    }

    [AvaloniaFact]
    public void RemoveDuplicateRules_KeepsFirstCopyInOrder()
    {
        var a = Category("A", "x", "y", "x", "z", "y");
        var vm = BuildViewModel(a);

        Assert.Equal(2, vm.RemoveDuplicateRules(a));
        Assert.Equal("x,y,z", Rules(a));
        Assert.Equal(0, vm.RemoveDuplicateRules(a));
    }

    [AvaloniaFact]
    public void RuleKey_DescriptionAndActiveIgnored_TypeAndWholeWordCount()
    {
        var r1 = Rule("x");
        var r2 = Rule("x");
        r2.Description = "other";
        r2.IsActive = false;
        Assert.Equal(RuleCategoryMerger.RuleKey(r1), RuleCategoryMerger.RuleKey(r2));

        var r3 = Rule("x");
        r3.Type = MultipleReplaceType.CaseInsensitive;
        Assert.NotEqual(RuleCategoryMerger.RuleKey(r1), RuleCategoryMerger.RuleKey(r3));

        var r4 = Rule("x");
        r4.WholeWord = true;
        Assert.NotEqual(RuleCategoryMerger.RuleKey(r1), RuleCategoryMerger.RuleKey(r4));

        var r5 = Rule("x");
        r5.ReplaceWith = "something else";
        Assert.NotEqual(RuleCategoryMerger.RuleKey(r1), RuleCategoryMerger.RuleKey(r5));
    }

    [AvaloniaFact]
    public void AddImportedCategories_SameNameMerges_NewNameAdds()
    {
        var existing = Category("Default", "a", "b");
        var vm = BuildViewModel(existing);

        var result = vm.AddImportedCategories(new[]
        {
            Category(" default ", "b", "c"),
            Category("Names", "n"),
        });

        Assert.Equal((1, 1, 1), result);
        Assert.Equal(2, vm.Nodes.Count);
        Assert.Equal("a,b,c", Rules(existing));
        Assert.Equal("Names", vm.Nodes[1].CategoryName);
    }

    [AvaloniaFact]
    public void AddImportedCategories_TwoSameNamesInOneFile_EndUpAsOne()
    {
        var vm = BuildViewModel();

        var result = vm.AddImportedCategories(new[]
        {
            Category("Default", "a"),
            Category("Default", "a", "b"),
        });

        Assert.Equal((1, 1, 1), result);
        Assert.Single(vm.Nodes);
        Assert.Equal("a,b", Rules(vm.Nodes[0]));
    }
}
