using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Config;
using System.Collections.ObjectModel;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Tools.MarkupRepair;

public partial class MarkupSelection : ObservableObject
{
    [ObservableProperty] private bool _isSelected = true;
}

public record MarkupRow(int Number, string Before, string After, MarkupSelection Selection);

public partial class FixMarkupViewModel : ObservableObject
{
    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }
    public Subtitle FixedSubtitle { get; private set; } = new();
    public MarkupOptions Options { get; } = new();
    public ObservableCollection<MarkupRow> Rows { get; } = new();
    [ObservableProperty] private string _statusText = string.Empty;

    public void Initialize(Subtitle subtitle)
    {
        FixedSubtitle = new Subtitle(subtitle, generateNewId: false);
        Options.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    private void Refresh()
    {
        var rejected = Rows.Where(r => !r.Selection.IsSelected).Select(r => r.Number).ToHashSet();
        Rows.Clear();
        foreach (var group in SubtitleMarkup.GetCorrections(FixedSubtitle, Options.Selected).GroupBy(c => c.Group))
        {
            var selection = new MarkupSelection { IsSelected = !group.Any(c => rejected.Contains(c.Index + 1)) };
            selection.PropertyChanged += (_, _) => UpdateStatus();
            foreach (var change in group)
            {
                Rows.Add(new MarkupRow(change.Index + 1, FixedSubtitle.Paragraphs[change.Index].Text, change.Text, selection));
            }
        }

        UpdateStatus();
    }

    private bool _selecting;

    private void UpdateStatus()
    {
        if (!_selecting)
        {
            var l = Se.Language.Tools.AiReview;
            StatusText = Rows.Count == 0 ? l.NoIssuesFound :
                string.Format(l.XSuggestionsYSelected, Rows.Count, Rows.Count(r => r.Selection.IsSelected));
        }
    }

    private void SetSelection(bool value)
    {
        _selecting = true;
        foreach (var row in Rows)
        {
            row.Selection.IsSelected = value;
        }

        _selecting = false;
        UpdateStatus();
    }

    [RelayCommand]
    private void SelectAll() => SetSelection(true);

    [RelayCommand]
    private void SelectNone() => SetSelection(false);

    [RelayCommand]
    private void Ok()
    {
        Se.Settings.Tools.BatchConvert.FixMarkup = Options.Selected;
        foreach (var row in Rows.Where(r => r.Selection.IsSelected))
        {
            FixedSubtitle.Paragraphs[row.Number - 1].Text = row.After;
            OkPressed = true;
        }

        Window?.Close();
    }

    [RelayCommand]
    private void Cancel() => Window?.Close();
}
