using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nikse.SubtitleEdit.Features.Video.TextToSpeech.ReviewSpeech;

public partial class ReviewRow : ObservableObject
{
    /// <summary>Speech sped up more than this is hard to follow, so the review window marks the line.</summary>
    internal const double HighSpeedFactor = 1.5;

    [ObservableProperty] private bool _include;
    [ObservableProperty] private int _number;
    [ObservableProperty] private string _voice;
    [ObservableProperty] private string _cps;
    [ObservableProperty] private string _speed;
    [ObservableProperty] private IBrush _speedBackgroundBrush = Brushes.Transparent;
    [ObservableProperty] private string _text;
    [ObservableProperty] private string? _spokenText;
    [ObservableProperty] private bool _hasHistory;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private bool _isPlayingEnabled;

    public TtsStepResult StepResult { get; set; }
    public List<ReviewHistoryRow> HistoryItems { get; set; }

    // Mirror of StepResult.Paragraph used by the AudioVisualizer in ReviewSpeechWindow. Stored
    // on the row itself so lookup is direct (no Lines.IndexOf, which would break under sorting).
    public SubtitleLineViewModel? WaveformParagraph { get; set; }

    // Snapshots taken when the window opens, used on OK to detect text edits and map them back
    // to the main subtitle (see ReviewTextChange). The times must be captured up front because
    // waveform drags mutate StepResult.Paragraph while the window is open.
    public string OriginalText { get; set; } = string.Empty;
    public double OriginalStartMs { get; set; }
    public double OriginalEndMs { get; set; }

    public ReviewRow()
    {
        Include = true;
        Number = 0;
        Voice = string.Empty;
        Cps = string.Empty;
        Speed = string.Empty;
        Text = string.Empty;
        StepResult = new TtsStepResult();
        HistoryItems = new List<ReviewHistoryRow>();
        HasHistory = false;
    }

    internal void SetSpeed(float speedFactor)
    {
        // Compared as shown, so two lines that both read "1.5" look the same.
        var speed = Math.Round(speedFactor, 2);
        Speed = speed.ToString(CultureInfo.CurrentCulture);
        SpeedBackgroundBrush = speed > HighSpeedFactor
            ? new ImmutableSolidColorBrush(Se.Settings.General.ErrorColor.FromHexToColor())
            : Brushes.Transparent;
    }

    internal void StartHistory()
    {
        HistoryItems.Add(new ReviewHistoryRow
        {
            Number = 1,
            FileName = StepResult.CurrentFileName,
            VoiceName = StepResult.Voice?.Name ?? string.Empty,
            Voice = StepResult.Voice,
            Speed = StepResult.SpeedFactor,
            EngineName = StepResult.EngineName,
            Model = StepResult.Model,
            Instruction = StepResult.Instruction,
        });
    }

    internal void AddHistory(Voices.Voice voice, string processedFileName, string engineName, string model, string instruction)
    {
        HistoryItems.Add(new ReviewHistoryRow
        {
            Number = HistoryItems.Count + 1,
            FileName = processedFileName,
            VoiceName = voice.Name,
            Voice = voice,
            Speed = StepResult.SpeedFactor,
            EngineName = engineName,
            Model = model,
            Instruction = instruction,
        });

        HasHistory = true;
    }
}