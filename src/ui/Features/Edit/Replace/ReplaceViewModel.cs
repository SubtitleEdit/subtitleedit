using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Edit.Find;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using static Nikse.SubtitleEdit.Logic.FindService;

namespace Nikse.SubtitleEdit.Features.Edit.Replace;

public partial class ReplaceViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<string> _searchHistory;
    [ObservableProperty] private string _searchText;
    [ObservableProperty] private bool _wholeWord;
    [ObservableProperty] private string _replaceText;
    [ObservableProperty] private string _countResult;
    [ObservableProperty] private string _resultIcon;
    [ObservableProperty] private ObservableCollection<ReplaceScopeDisplay> _scopes;
    [ObservableProperty] private ReplaceScopeDisplay _selectedScope;

    /// <summary>
    /// The scope picker only makes sense with an editable original text column on screen, and is
    /// hidden otherwise (SE 4 showed it disabled) - see <see cref="EffectiveScope"/>.
    /// </summary>
    [ObservableProperty] private bool _isScopeVisible;

    /// <summary>
    /// Replace and Replace all also save the replacement as a multiple replace rule (#16221). Off
    /// each time the window opens, so it cannot be left on by accident.
    /// </summary>
    [ObservableProperty] private bool _saveAsRule;
    [ObservableProperty] private ObservableCollection<string> _ruleCategories;
    [ObservableProperty] private string? _selectedRuleCategory;

    [ObservableProperty]
    public partial FindMode FindMode { get; set; }

    public Window? Window { get; set; }
    public Action? FocusSearchBox { get; set; }

    /// <summary>
    /// The scope to apply: the picked one while the picker is shown, otherwise both columns - which
    /// with no original loaded means the text column, the only one there is.
    /// </summary>
    public FindScope EffectiveScope => IsScopeVisible ? SelectedScope.Scope : FindScope.TextAndOriginal;

    public bool FocusReplaceOnOpen { get; set; }
    public bool FindNextPressed { get; private set; }
    public bool ReplacePressed { get; private set; }
    public bool ReplaceAllPressed { get; private set; }
    public bool ResultFound { get; set; }

    /// <summary>
    /// Occurrences replaced with the current search text: the Replace all total, plus one per
    /// Replace &amp; find next that changed something (#15165 asked for a running tally there).
    /// </summary>
    public int ReplacedCount { get; private set; }

    private IFindService? _findService;
    private List<string> _subs = new List<string>();
    private List<string>? _originalSubs;
    private IFindResult? _findResult;

    public ReplaceViewModel()
    {
        SearchHistory = new ObservableCollection<string>(new List<string>());
        SearchText = string.Empty;
        ReplaceText = string.Empty;
        CountResult = string.Empty;
        ResultIcon = IconNames.Information;
        Scopes = new ObservableCollection<ReplaceScopeDisplay>(ReplaceScopeDisplay.List());
        SelectedScope = Scopes[0];
        RuleCategories = new ObservableCollection<string>();

        LoadSettings();
    }

    private void LoadSettings()
    {
        WholeWord = Se.Settings.Edit.Find.FindWholeWords;

        FindMode = Se.Settings.Edit.Find.FindSearchType switch
        {
            nameof(FindMode.CaseInsensitive) => FindMode.CaseInsensitive,
            nameof(FindMode.CaseSensitive) => FindMode.CaseSensitive,
            _ => FindMode.RegularExpression
        };

        var scope = Se.Settings.Edit.Find.ReplaceIn switch
        {
            nameof(FindScope.TextOnly) => FindScope.TextOnly,
            nameof(FindScope.OriginalOnly) => FindScope.OriginalOnly,
            _ => FindScope.TextAndOriginal
        };
        SelectedScope = Scopes.First(p => p.Scope == scope);
    }

    [RelayCommand]
    private void ShowHistory(string text)
    {
        SearchText = text;
        FocusSearchBox?.Invoke();
    }

    [RelayCommand]
    private void RemoveHistoryItem(string text)
    {
        SearchHistory.Remove(text);
        _findService?.RemoveFromSearchHistory(text);
    }

    [RelayCommand]
    private void ClearHistory()
    {
        foreach (var text in SearchHistory.ToList())
        {
            RemoveHistoryItem(text);
        }
    }

    /// <summary>
    /// Called by the main window after Replace all: shows the total in the window itself, where the
    /// user is looking - the status bar underneath the dialog was easy to miss (#15165).
    /// </summary>
    public void ReportReplaceAll(int count)
    {
        ReplacedCount = count;
        ShowReplacedCount();
    }

    /// <summary>
    /// Called by the main window for each Replace &amp; find next that actually changed a line.
    /// </summary>
    public void ReportReplaced(int count)
    {
        if (count <= 0)
        {
            return;
        }

        ReplacedCount += count;
        ShowReplacedCount();
    }

    private void ShowReplacedCount()
    {
        ResultIcon = FindResultText.Icon(ReplacedCount);
        CountResult = FindResultText.Replaced(ReplacedCount);
    }

    // A new search text starts a new tally; a stale "Replaced 12 occurrences" would then
    // describe a search that no longer exists.
    partial void OnSearchTextChanged(string value)
    {
        ReplacedCount = 0;
        CountResult = string.Empty;
    }

    // Read when the switch is turned on: the window stays open while the rules are edited elsewhere.
    partial void OnSaveAsRuleChanged(bool value)
    {
        if (!value)
        {
            return;
        }

        var settings = Se.Settings.Edit.MultipleReplace;
        var selected = SelectedRuleCategory ?? settings.LastCategory;
        RuleCategories.Clear();
        foreach (var category in settings.Categories)
        {
            RuleCategories.Add(category.Name);
        }

        if (RuleCategories.Count == 0)
        {
            RuleCategories.Add(Se.Language.General.Default);
        }

        SelectedRuleCategory = RuleCategories.FirstOrDefault(p => RuleCategoryMerger.SameCategoryName(p, selected)) ?? RuleCategories[0];
    }

    private void SaveRule()
    {
        if (!SaveAsRule || string.IsNullOrEmpty(SearchText) || SelectedRuleCategory == null)
        {
            return;
        }

        var find = TrimWholeWordSearch(SearchText, WholeWord, FindMode);
        var isRegex = FindMode == FindMode.RegularExpression;
        if (isRegex)
        {
            if (!RegexUtils.IsValidRegex(find))
            {
                return;
            }

            // Multiple replace matches ^ and $ at every line, this window only at the start and the
            // end of the text.
            var withoutLiterals = find.Replace("\\^", string.Empty).Replace("\\$", string.Empty).Replace("[^", string.Empty);
            if (withoutLiterals.Contains('^') || withoutLiterals.Contains('$'))
            {
                find = "(?-m)" + find;
            }
        }

        RuleCategoryMerger.AddRule(Se.Settings.Edit.MultipleReplace, SelectedRuleCategory, new MultipleReplaceRule
        {
            Find = find,
            ReplaceWith = TrimWholeWordReplace(SearchText, ReplaceText ?? string.Empty, WholeWord, FindMode),
            Active = true,
            WholeWord = WholeWord && !isRegex,
            Type = FindMode switch
            {
                FindMode.CaseSensitive => MultipleReplaceType.CaseSensitive,
                FindMode.RegularExpression => MultipleReplaceType.RegularExpression,
                _ => MultipleReplaceType.CaseInsensitive,
            },
        });
    }

    [RelayCommand]
    private async Task Replace()
    {
        ReplacePressed = true;
        ReplaceAllPressed = false;
        FindNextPressed = false;
        SaveSettings();
        SaveRule();
        if (_findResult != null)
        {
            await _findResult.HandleReplaceResult(this);
        }
    }

    [RelayCommand]
    private async Task ReplaceAll()
    {
        ReplacePressed = false;
        ReplaceAllPressed = true;
        FindNextPressed = false;
        SaveSettings();
        SaveRule();
        if (_findResult != null)
        {
            await _findResult.HandleReplaceResult(this);
        }
    }

    [RelayCommand]
    private async Task FindNext()
    {
        CountResult = string.Empty;
        ReplacePressed = false;
        ReplaceAllPressed = false;
        FindNextPressed = true;
        SaveSettings();
        if (_findResult != null)
        {
            await _findResult.HandleReplaceResult(this);
        }
    }

    [RelayCommand]
    private void Count()
    {
        _findResult?.RequestFindData();

        CountResult = string.Empty;
        if (_findService == null || string.IsNullOrEmpty(SearchText))
        {
            return;
        }

        var count = _findService.Count(SearchText, _subs, WholeWord, FindMode, _originalSubs, EffectiveScope);
        ResultIcon = FindResultText.Icon(count);
        CountResult = FindResultText.Found(count);
    }

    internal void SaveSettings()
    {
        Se.Settings.Edit.Find.FindWholeWords = WholeWord;
        Se.Settings.Edit.Find.FindSearchType = FindMode.ToString();

        // Only remember a scope the user could actually see and pick (SE 4 did the same by
        // leaving the setting alone while its combo box was disabled).
        if (IsScopeVisible)
        {
            Se.Settings.Edit.Find.ReplaceIn = SelectedScope.Scope.ToString();
        }
    }
    
    internal void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Window?.Close();
        }
        else if (e.Key == Key.Delete && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (!string.IsNullOrWhiteSpace(SearchText) &&
                SearchHistory.Contains(SearchText))
            {
                RemoveHistoryItem(SearchText);
                SearchText = string.Empty;
                e.Handled = true;
            }
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/edit", "replace");
        }
        else
        {
            UiUtil.TryInvokeBareAccessKey(Window, e);
        }
    }

    internal void RefreshSubtitles(List<string> subs, List<string>? originalSubs = null, bool canEditOriginal = false)
    {
        _subs = subs;
        _originalSubs = originalSubs;
        IsScopeVisible = canEditOriginal;
    }

    internal void InitializeFindData(IFindService findService, List<string> subs, string selectedText, IFindResult findResult, List<string>? originalSubs = null, bool canEditOriginal = false)
    {
        _findService = findService;
        _subs = subs;
        _originalSubs = originalSubs;
        _findResult = findResult;
        IsScopeVisible = canEditOriginal;
        if (!string.IsNullOrEmpty(selectedText))
        {
            SearchText = RegexUtils.EscapeNewLines(selectedText);
        }

        SearchHistory.Clear();
        foreach (var item in findService.SearchHistory)
        {
            SearchHistory.Add(RegexUtils.EscapeNewLines(item));
        }
    }

    internal async void FindTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await FindNextCommand.ExecuteAsync(null);
        }
    }

    internal async void ReplaceTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await ReplaceCommand.ExecuteAsync(null);
        }
    }
}