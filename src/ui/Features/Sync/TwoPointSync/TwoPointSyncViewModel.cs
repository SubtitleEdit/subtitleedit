using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Sync.PointSyncViaOther;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Nikse.SubtitleEdit.Features.Sync.TwoPointSync;

public partial class TwoPointSyncViewModel : ObservableObject
{
    private List<SubtitleLineViewModel> _lines = [];
    public ObservableCollection<string> Choices { get; } = [];
    public Window? Window { get; set; }
    public List<SubtitleLineViewModel>? Result { get; private set; }

    [ObservableProperty] private int _firstIndex = -1;
    [ObservableProperty] private int _lastIndex = -1;
    [ObservableProperty] private TimeSpan _firstTime;
    [ObservableProperty] private TimeSpan _lastTime;
    [ObservableProperty] private string _error = string.Empty;

    public void Initialize(List<SubtitleLineViewModel> lines)
    {
        _lines = lines;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            Choices.Add($"#{i + 1}   {new TimeCode(line.StartTime).ToDisplayString()}   {line.Text.ReplaceLineEndings(" ")}");
        }

        FirstIndex = 0;
        LastIndex = lines.Count - 1;
    }

    partial void OnFirstIndexChanged(int value)
    {
        if (value >= 0)
        {
            FirstTime = _lines[value].StartTime;
        }
    }

    partial void OnLastIndexChanged(int value)
    {
        if (value >= 0)
        {
            LastTime = _lines[value].StartTime;
        }
    }

    [RelayCommand]
    private void Ok()
    {
        if (FirstIndex < 0 || LastIndex <= FirstIndex ||
            _lines[FirstIndex].StartTime >= _lines[LastIndex].StartTime || FirstTime >= LastTime)
        {
            Error = Se.Language.Sync.InvalidSyncTimes;
            return;
        }

        Result = PointSyncer.PointSync(_lines, [Point(FirstIndex, FirstTime), Point(LastIndex, LastTime)]);
        Window?.Close();
    }

    private SyncPoint Point(int index, TimeSpan target)
    {
        var line = _lines[index];
        return new SyncPoint(line, index, new SubtitleLineViewModel(line) { StartTime = target }, index);
    }

    [RelayCommand]
    private void Cancel() => Window?.Close();
}
