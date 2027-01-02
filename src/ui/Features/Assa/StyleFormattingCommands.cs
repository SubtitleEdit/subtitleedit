using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Assa;

/// <summary>One formatting snapshot per editor dialog, shared by all its style lists.</summary>
internal sealed partial class StyleFormattingCommands<T>(Action<T, T> copyFormatting, Action<T>? onFormatted = null)
    where T : class, new()
{
    private T? _copiedFormatting;

    internal void SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        CopyFormattingCommand.NotifyCanExecuteChanged();
        PasteFormattingCommand.NotifyCanExecuteChanged();
    }

    private static bool CanCopyFormatting(TableView? grid) => grid?.SelectedItems?.Count == 1;

    [RelayCommand(CanExecute = nameof(CanCopyFormatting))]
    private void CopyFormatting(TableView grid)
    {
        if (grid.SelectedItems is not { Count: 1 } items || items[0] is not T source)
        {
            return;
        }

        _copiedFormatting = new T();
        copyFormatting(_copiedFormatting, source);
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

        foreach (var target in grid.SelectedItems.Cast<T>())
        {
            copyFormatting(target, _copiedFormatting);
            onFormatted?.Invoke(target);
        }
    }
}
