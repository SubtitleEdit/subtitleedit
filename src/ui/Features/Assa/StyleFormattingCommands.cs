using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Assa;

/// <summary>One formatting snapshot per editor dialog, shared by its file and library lists.</summary>
internal sealed partial class StyleFormattingCommands(Action<StyleDisplay> onFormatted)
{
    private StyleDisplay? _copiedFormatting;

    internal void SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        CopyFormattingCommand.NotifyCanExecuteChanged();
        PasteFormattingCommand.NotifyCanExecuteChanged();
    }

    private static bool CanCopyFormatting(TableView? grid) => grid?.SelectedItems?.Count == 1;

    [RelayCommand(CanExecute = nameof(CanCopyFormatting))]
    private void CopyFormatting(TableView grid)
    {
        if (grid.SelectedItems is not { Count: 1 } items || items[0] is not StyleDisplay source)
        {
            return;
        }

        _copiedFormatting = new StyleDisplay();
        _copiedFormatting.CopyFormattingFrom(source);
        PasteFormattingCommand.NotifyCanExecuteChanged();
    }

    private bool CanPasteFormatting(TableView? grid) => _copiedFormatting != null && grid?.SelectedItems?.Count > 0;

    [RelayCommand(CanExecute = nameof(CanPasteFormatting))]
    private void PasteFormatting(TableView grid)
    {
        if (_copiedFormatting == null || grid.SelectedItems == null)
        {
            return;
        }

        foreach (var target in grid.SelectedItems.Cast<StyleDisplay>())
        {
            target.CopyFormattingFrom(_copiedFormatting);
            onFormatted(target);
        }
    }
}
