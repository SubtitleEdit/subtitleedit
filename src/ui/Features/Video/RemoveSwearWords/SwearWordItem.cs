using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

/// <summary>A found word in the list, with its block in the waveform.</summary>
public partial class SwearWordItem : ObservableObject
{
    private static readonly (IBrush Text, IBrush Background) MuteBadge = EditorChrome.RowBadge(Color.FromRgb(0xB4, 0xBC, 0xC8), Color.FromRgb(0x4A, 0x55, 0x65));
    private static readonly (IBrush Text, IBrush Background) BeepBadge = EditorChrome.RowBadge(Color.FromRgb(0xE8, 0xB0, 0x50), Color.FromRgb(0x9E, 0x5E, 0x00));
    private static readonly (IBrush Text, IBrush Background) ReplaceBadge = EditorChrome.RowBadge(Color.FromRgb(0x6E, 0xCB, 0x97), Color.FromRgb(0x1F, 0x7A, 0x4C));

    [ObservableProperty] private bool _isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionText), nameof(ActionBrush), nameof(ActionBackground), nameof(IsMute), nameof(IsBeep), nameof(IsReplace))]
    private SwearWordAction _action;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionText))]
    private string _replacement;

    private readonly Action<SwearWordItem> _onChanged;
    private string _listReplacement;

    public SwearWordItem(
        string word, string sentenceBefore, string sentenceAfter, int firstWordIndex, int lastWordIndex, double startSeconds, double endSeconds,
        SwearWordAction action, string replacement, Action<SwearWordItem> onChanged)
    {
        Word = word;
        DetectedStartSeconds = startSeconds;
        SentenceBefore = sentenceBefore;
        SentenceAfter = sentenceAfter;
        FirstWordIndex = firstWordIndex;
        LastWordIndex = lastWordIndex;
        Line = new SubtitleLineViewModel { Text = word };
        SetTimes(startSeconds, endSeconds);
        _isSelected = true;
        _action = action;
        _replacement = replacement;
        _listReplacement = replacement;
        _onChanged = onChanged;
    }

    /// <summary>The word as it was heard, or a note for a stretch the user marked.</summary>
    public string Word { get; }
    public string SentenceBefore { get; }
    public string SentenceAfter { get; }
    public int FirstWordIndex { get; }
    public int LastWordIndex { get; }

    /// <summary>The block in the waveform; dragging its edges changes the times.</summary>
    public SubtitleLineViewModel Line { get; }

    /// <summary>The user moved it, so "Start earlier" leaves it alone.</summary>
    public bool IsMovedByHand { get; set; }

    /// <summary>Start before the audio-only "Start earlier" adjustment.</summary>
    internal double DetectedStartSeconds { get; init; }

    public double StartSeconds => Line.StartTime.TotalSeconds;
    public double EndSeconds => Line.EndTime.TotalSeconds;
    public TimeSpan StartTime => Line.StartTime;

    public bool IsMute { get => Action == SwearWordAction.Mute; set => SetAction(value, SwearWordAction.Mute); }
    public bool IsBeep { get => Action == SwearWordAction.Beep; set => SetAction(value, SwearWordAction.Beep); }
    public bool IsReplace { get => Action == SwearWordAction.Replace; set => SetAction(value, SwearWordAction.Replace); }

    public string ActionText => Action switch
    {
        SwearWordAction.Beep => Se.Language.Video.RemoveSwearWords.Beep,
        SwearWordAction.Replace when !string.IsNullOrWhiteSpace(Replacement) => "\u2192 " + Replacement,
        _ => Se.Language.Video.RemoveSwearWords.Mute,
    };

    public IBrush ActionBrush => GetBadge().Text;
    public IBrush ActionBackground => GetBadge().Background;

    public SwearWordSelection ToSelection() => new(StartSeconds, EndSeconds, Action, Replacement, FirstWordIndex, LastWordIndex);

    public void SetTimes(double startSeconds, double endSeconds)
    {
        Line.StartTime = TimeSpan.FromSeconds(startSeconds);
        Line.EndTime = TimeSpan.FromSeconds(endSeconds);
        Line.UpdateDuration();
        OnTimesChanged();
    }

    /// <summary>Takes the replacement of an edited word list, unless the user wrote another one here.</summary>
    public void SetListReplacement(string replacement)
    {
        if (Replacement == _listReplacement)
        {
            Replacement = replacement;
        }

        _listReplacement = replacement;
    }

    public void OnTimesChanged() => OnPropertyChanged(nameof(StartTime));

    private (IBrush Text, IBrush Background) GetBadge() => Action switch
    {
        SwearWordAction.Beep => BeepBadge,
        SwearWordAction.Replace when !string.IsNullOrWhiteSpace(Replacement) => ReplaceBadge,
        _ => MuteBadge,
    };

    // A radio button that is switched off is always followed by the one that is switched on.
    private void SetAction(bool isOn, SwearWordAction action)
    {
        if (isOn)
        {
            Action = action;
        }
    }

    partial void OnIsSelectedChanged(bool value) => _onChanged(this);
    partial void OnActionChanged(SwearWordAction value) => _onChanged(this);

    partial void OnReplacementChanged(string value)
    {
        OnPropertyChanged(nameof(ActionBrush));
        OnPropertyChanged(nameof(ActionBackground));
        _onChanged(this);
    }
}
