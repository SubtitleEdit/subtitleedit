using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

public partial class SwearWordListItem : ObservableObject
{
    [ObservableProperty] private string _text;
    [ObservableProperty] private string _replacement;
    [ObservableProperty] private bool _isMild;

    public SwearWordListItem(SwearWord word)
    {
        _text = word.Text;
        _replacement = word.Replacement;
        _isMild = word.IsMild;
    }

    public SwearWord ToSwearWord() => new(Text ?? string.Empty, Replacement ?? string.Empty, IsMild);
}

public partial class SwearWordListViewModel : ObservableObject
{
    /// <summary>What the speech-to-text model understands and there is no shipped list for can be added too.</summary>
    private static readonly string[] ExtraLanguages =
        { "bg", "cs", "el", "et", "fi", "hr", "hu", "lt", "lv", "mt", "ro", "sk", "sl", "sv", "uk" };

    [ObservableProperty] private ObservableCollection<SwearWordLanguage> _languages = new();
    [ObservableProperty] private SwearWordLanguage? _selectedLanguage;
    [ObservableProperty] private ObservableCollection<SwearWordListItem> _words = new();
    [ObservableProperty] private SwearWordListItem? _selectedWord;

    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }
    public Action<SwearWordListItem>? ScrollIntoView { get; set; }

    /// <summary>The lists that were opened, so switching language keeps the edits until OK.</summary>
    private readonly Dictionary<string, List<SwearWord>> _lists = new();
    private readonly string _folder;

    public SwearWordListViewModel() : this(Se.DictionariesFolder)
    {
    }

    internal SwearWordListViewModel(string folder)
    {
        _folder = folder;
    }

    public void Initialize(string languageCode)
    {
        Languages.Clear();
        foreach (var language in SwearWordListFile.GetLanguages(_folder)
                     .Union(ExtraLanguages)
                     .Union(new[] { languageCode })
                     .Select(code => new SwearWordLanguage(code, RemoveSwearWordsViewModel.GetLanguageName(code)))
                     .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            Languages.Add(language);
        }

        SelectedLanguage = Languages.First(p => p.Code == languageCode);
    }

    partial void OnSelectedLanguageChanged(SwearWordLanguage? oldValue, SwearWordLanguage? newValue)
    {
        Keep(oldValue);
        if (newValue != null)
        {
            Show(_lists.TryGetValue(newValue.Code, out var words) ? words : SwearWordListFile.Load(_folder, newValue.Code));
        }
    }

    private void Keep(SwearWordLanguage? language)
    {
        if (language != null)
        {
            _lists[language.Code] = Words.Select(p => p.ToSwearWord()).ToList();
        }
    }

    private void Show(IEnumerable<SwearWord> words)
    {
        Words.Clear();
        foreach (var word in words)
        {
            Words.Add(new SwearWordListItem(word));
        }

        SelectedWord = Words.FirstOrDefault();
    }

    [RelayCommand]
    private void Add()
    {
        var item = new SwearWordListItem(new SwearWord(string.Empty, string.Empty, false));
        Words.Insert(SelectedWord == null ? 0 : Words.IndexOf(SelectedWord) + 1, item);
        SelectedWord = item;
        ScrollIntoView?.Invoke(item);
    }

    [RelayCommand]
    private void Remove()
    {
        if (SelectedWord == null)
        {
            return;
        }

        var index = Words.IndexOf(SelectedWord);
        Words.RemoveAt(index);
        SelectedWord = Words.Count == 0 ? null : Words[Math.Min(index, Words.Count - 1)];
    }

    [RelayCommand]
    private async Task ResetToDefault()
    {
        if (Window == null || SelectedLanguage == null)
        {
            return;
        }

        var l = Se.Language.Video.RemoveSwearWords;
        if (await MessageBox.Show(Window, l.WordListTitle, l.ResetToDefaultQuestion, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question) == MessageBoxResult.Yes)
        {
            Show(SwearWordListFile.LoadShipped(_folder, SelectedLanguage.Code));
        }
    }

    [RelayCommand]
    private async Task Ok()
    {
        Keep(SelectedLanguage);
        try
        {
            foreach (var (language, words) in _lists)
            {
                SwearWordListFile.Save(_folder, language, words);
            }
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Could not save the swear word list");
            if (Window != null)
            {
                await MessageBox.Show(Window, Se.Language.General.Error, exception.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            return;
        }

        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel() => Window?.Close();

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/remove-swear-words");
        }
    }
}
