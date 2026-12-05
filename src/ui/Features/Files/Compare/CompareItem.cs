using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.ValueConverters;
using System;
using System.Globalization;

namespace Nikse.SubtitleEdit.Features.Files.Compare;

public partial class CompareItem : ObservableObject
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(NumberDisplay))] private int _number;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StartTimeDisplay))] private TimeSpan _startTime;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(EndTimeDisplay))] private TimeSpan _endTime;
    [ObservableProperty] private TimeSpan _duration;
    [ObservableProperty] private string _text;
    [ObservableProperty] private StackPanel _textPanel;
    [ObservableProperty] private string _originalText;
    [ObservableProperty] private IBrush _backgroundBrush;
    [ObservableProperty] private IBrush _numberBackgroundBrush;
    [ObservableProperty] private IBrush _startTimeBackgroundBrush;
    [ObservableProperty] private IBrush _endTimeBackgroundBrush;
    [ObservableProperty] private IBrush _textBackgroundBrush;
    public bool HasDifference { get; set; }

    /// <summary>The line this item shows; null for the blank filler that aligns the two sides.</summary>
    public SubtitleLineViewModel? Line { get; }

    public bool IsDefault => Text == string.Empty && Number == 0 && Duration == TimeSpan.Zero && StartTime == TimeSpan.Zero;
    public string NumberDisplay => IsDefault ? string.Empty : Number.ToString();
    public string StartTimeDisplay => IsDefault ? string.Empty : FormatTime(StartTime);
    public string EndTimeDisplay => IsDefault ? string.Empty : FormatTime(EndTime);

    private static string FormatTime(TimeSpan ts) =>
        (string)TimeSpanToDisplayFullConverter.Instance.Convert(ts, typeof(string), null, CultureInfo.CurrentCulture);

    public CompareItem()
    {
        Text = string.Empty;
        OriginalText = string.Empty;
        StartTime = TimeSpan.Zero;
        EndTime = TimeSpan.Zero;
        Duration = TimeSpan.Zero;
        BackgroundBrush = new SolidColorBrush(Colors.Transparent);
        NumberBackgroundBrush = new SolidColorBrush(Colors.Transparent);
        StartTimeBackgroundBrush = new SolidColorBrush(Colors.Transparent);
        EndTimeBackgroundBrush = new SolidColorBrush(Colors.Transparent);
        TextBackgroundBrush = new SolidColorBrush(Colors.Transparent);
        TextPanel = new StackPanel();
    }

    public CompareItem(SubtitleLineViewModel line, bool selectable = false)
    {
        Text = line.Text;
        OriginalText = line.OriginalText;
        StartTime = line.StartTime;
        EndTime = line.EndTime;
        Duration = line.Duration;
        Number = line.Number;
        Line = line;
        BackgroundBrush = new SolidColorBrush(Colors.Transparent);
        NumberBackgroundBrush = new SolidColorBrush(Colors.Transparent);
        StartTimeBackgroundBrush = new SolidColorBrush(Colors.Transparent);
        EndTimeBackgroundBrush = new SolidColorBrush(Colors.Transparent);
        TextBackgroundBrush = new SolidColorBrush(Colors.Transparent);

        // Right to left text needs the paragraph direction of its content, or the line reads
        // backwards - the same rule the subtitle grid applies through TextToFlowDirectionConverter (#13435).
        Control label = selectable
            ? new SelectableTextBlock
            {
                Text = line.Text,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
            }
            : UiUtil.MakeLabel(line.Text);
        label.FlowDirection = TextToFlowDirectionConverter.GetFlowDirection(line.Text);
        TextPanel = new StackPanel
        {
            Children = { label }
        };
    }
}
