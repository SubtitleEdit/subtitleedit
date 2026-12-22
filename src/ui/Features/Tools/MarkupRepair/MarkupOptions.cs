using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Tools.MarkupRepair;

public partial class MarkupOptions : ObservableObject
{
    [ObservableProperty] private bool _balanceTags;
    [ObservableProperty] private bool _joinSplitTags;
    [ObservableProperty] private bool _quoteAttributes;
    [ObservableProperty] private bool _removeEmptyTags;
    [ObservableProperty] private bool _removeDuplicateTags;
    [ObservableProperty] private bool _fixNesting;

    public MarkupOptions() => Load(Se.Settings.Tools.BatchConvert.FixMarkup);

    public void Load(MarkupFixes fixes)
    {
        BalanceTags = fixes.HasFlag(MarkupFixes.BalanceTags);
        JoinSplitTags = fixes.HasFlag(MarkupFixes.JoinSplitTags);
        QuoteAttributes = fixes.HasFlag(MarkupFixes.QuoteAttributes);
        RemoveEmptyTags = fixes.HasFlag(MarkupFixes.RemoveEmptyTags);
        RemoveDuplicateTags = fixes.HasFlag(MarkupFixes.RemoveDuplicateTags);
        FixNesting = fixes.HasFlag(MarkupFixes.FixNesting);
    }

    public MarkupFixes Selected =>
        (BalanceTags ? MarkupFixes.BalanceTags : MarkupFixes.None) |
        (JoinSplitTags ? MarkupFixes.JoinSplitTags : MarkupFixes.None) |
        (QuoteAttributes ? MarkupFixes.QuoteAttributes : MarkupFixes.None) |
        (RemoveEmptyTags ? MarkupFixes.RemoveEmptyTags : MarkupFixes.None) |
        (RemoveDuplicateTags ? MarkupFixes.RemoveDuplicateTags : MarkupFixes.None) |
        (FixNesting ? MarkupFixes.FixNesting : MarkupFixes.None);

    internal Control[] MakeRows()
    {
        var l = Se.Language.Tools.FixMarkup;
        return
        [
            EditorChrome.MakeSwitchRow(EditorChrome.MakeSwitch(nameof(BalanceTags), l.BalanceTags, this), l.BalanceTags),
            EditorChrome.MakeSwitchRow(EditorChrome.MakeSwitch(nameof(JoinSplitTags), l.JoinSplitTags, this), l.JoinSplitTags),
            EditorChrome.MakeSwitchRow(EditorChrome.MakeSwitch(nameof(QuoteAttributes), l.QuoteAttributes, this), l.QuoteAttributes),
            EditorChrome.MakeSwitchRow(EditorChrome.MakeSwitch(nameof(RemoveEmptyTags), l.RemoveEmptyTags, this), l.RemoveEmptyTags),
            EditorChrome.MakeSwitchRow(EditorChrome.MakeSwitch(nameof(RemoveDuplicateTags), l.RemoveDuplicateTags, this), l.RemoveDuplicateTags),
            EditorChrome.MakeSwitchRow(EditorChrome.MakeSwitch(nameof(FixNesting), l.FixNesting, this), l.FixNesting),
        ];
    }
}
