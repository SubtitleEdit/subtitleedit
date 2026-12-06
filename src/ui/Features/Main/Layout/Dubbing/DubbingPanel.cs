using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Voices;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Main.Layout.Dubbing;

/// <summary>
/// The script view of the dubbing layout (14): every line with its voicing status, its speaker
/// and buttons to play the original, play the voiced clip, voice it again or approve it. A bar
/// above gives each speaker a voice, and the header voices every new or changed line.
/// </summary>
internal static class DubbingPanel
{
    /// <summary>Line edits come in bursts; the summary and speaker bar are rebuilt once they settle.</summary>
    internal static readonly TimeSpan RefreshDelay = TimeSpan.FromMilliseconds(300);

    private static readonly ConditionalWeakTable<Control, Action> Refreshers = new();

    private static readonly (Color Dark, Color Light, Color DarkText, Color LightText)[] SpeakerColors =
    [
        (Color.Parse("#3C3489"), Color.Parse("#EEEDFE"), Color.Parse("#CECBF6"), Color.Parse("#3C3489")),
        (Color.Parse("#085041"), Color.Parse("#E1F5EE"), Color.Parse("#9FE1CB"), Color.Parse("#085041")),
        (Color.Parse("#712B13"), Color.Parse("#FAECE7"), Color.Parse("#F5C4B3"), Color.Parse("#712B13")),
        (Color.Parse("#72243E"), Color.Parse("#FBEAF0"), Color.Parse("#F4C0D1"), Color.Parse("#72243E")),
        (Color.Parse("#0C447C"), Color.Parse("#E6F1FB"), Color.Parse("#B5D4F4"), Color.Parse("#0C447C")),
        (Color.Parse("#633806"), Color.Parse("#FAEEDA"), Color.Parse("#FAC775"), Color.Parse("#633806")),
    ];

    private static IBrush[]? _speakerBackgrounds;
    private static IBrush[]? _speakerForegrounds;

    /// <summary>Runs the debounced refresh now - for tests, as the headless platform does not tick timers.</summary>
    internal static void RunPendingRefresh(Control panel)
    {
        if (Refreshers.TryGetValue(panel, out var refresh))
        {
            refresh();
        }
    }

    internal static Control Make(MainViewModel vm)
    {
        var session = DubbingSession.For(vm);

        var title = new TextBlock
        {
            Text = Se.Language.Main.DubbingTitle,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        };
        var voiceLabel = new TextBlock
        {
            Foreground = EditorChrome.DimTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var pickVoice = MakeButton(Se.Language.Main.DubbingVoiceDotDotDot, Se.Language.Main.DubbingPickVoiceTitle);
        var voiceAll = MakeButton(Se.Language.Main.DubbingVoiceNewAndChanged, Se.Language.Main.DubbingVoiceNewAndChanged);
        var stop = MakeButton(Se.Language.Main.DubbingStop, Se.Language.Main.DubbingStop);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { pickVoice, voiceAll, stop } };
        var header = new DockPanel { Margin = new Thickness(8, 6, 6, 4) };
        DockPanel.SetDock(buttons, Dock.Left);
        DockPanel.SetDock(title, Dock.Left);
        header.Children.Add(title);
        header.Children.Add(buttons);
        buttons.Margin = new Thickness(0, 0, 8, 0);
        header.Children.Add(voiceLabel);

        var speakers = new WrapPanel { Margin = new Thickness(8, 0, 6, 4) };

        var list = new ListBox
        {
            Background = Brushes.Transparent,
            ItemsSource = vm.Subtitles,
            [AutomationProperties.NameProperty] = Se.Language.Main.DubbingTitle,
        };

        var summary = new TextBlock
        {
            Foreground = EditorChrome.DimTextBrush,
            FontSize = EditorChrome.ScaledFont(11),
            Margin = new Thickness(8, 4, 8, 6),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var grid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star) { MinHeight = 60 },
                new RowDefinition(GridLength.Auto),
            },
            Background = EditorChrome.PanelBrush,
        };
        grid.Add(header, 0, 0);
        grid.Add(speakers, 1, 0);
        grid.Add(list, 2, 0);
        grid.Add(summary, 3, 0);

        // Every realized row registers its update here, so a change that can touch any row (a new
        // voice, a moved neighbour) reaches all of them.
        var rowUpdaters = new List<Action>();
        void UpdateRows()
        {
            foreach (var update in rowUpdaters.ToArray())
            {
                update();
            }
        }

        list.ItemTemplate = new FuncDataTemplate<SubtitleLineViewModel>((line, _) => line == null ? new Panel() : MakeRow(vm, session, line, rowUpdaters), supportsRecycling: false);

        pickVoice.Click += async (_, _) => await PromptForVoicesAsync(vm, session, vm.Subtitles);
        voiceAll.Click += async (_, _) =>
        {
            var lines = vm.Subtitles.Where(p => !p.IsReferenceOnly && session.NeedsVoicing(p)).ToList();
            if (lines.Count > 0 && await PromptForVoicesAsync(vm, session, lines))
            {
                session.Enqueue(lines);
            }
        };
        stop.Click += (_, _) => session.Stop();

        var refreshTimer = new DispatcherTimer { Interval = RefreshDelay };

        void RefreshHeader()
        {
            voiceLabel.Text = session.HasVoice
                ? session.DefaultVoice!.Engine.Name + " · " + session.DefaultVoice.Label + (session.DefaultVoice.Language != null ? " (" + session.DefaultVoice.Language.Name + ")" : string.Empty)
                : Se.Language.Main.DubbingNoVoice;
            stop.IsVisible = session.IsBusy;
        }

        void RefreshSummary()
        {
            if (session.IsBusy)
            {
                summary.Text = string.Format(CultureInfo.CurrentCulture, Se.Language.Main.DubbingVoicingXLeft, session.QueueLength);
                return;
            }

            int total = 0, voiced = 0, changed = 0, tooLong = 0;
            var lines = vm.Subtitles;
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                if (line.IsReferenceOnly || string.IsNullOrEmpty(DubbingSession.GetSpeakableText(line)))
                {
                    continue;
                }

                total++;
                var status = session.GetStatus(line);
                if (status is DubStatus.Voiced or DubStatus.Approved)
                {
                    voiced++;
                }
                else if (status == DubStatus.Stale)
                {
                    changed++;
                }

                if (session.GetOverrunSeconds(line, i + 1 < lines.Count ? lines[i + 1] : null) != null)
                {
                    tooLong++;
                }
            }

            summary.Text = string.Format(CultureInfo.CurrentCulture, Se.Language.Main.DubbingSummaryXYZW, voiced, total, changed, tooLong);
        }

        void RefreshSpeakers()
        {
            speakers.Children.Clear();
            var actors = GetActors(vm.Subtitles);
            speakers.IsVisible = actors.Count > 0 && session.HasVoice;
            if (!speakers.IsVisible)
            {
                return;
            }

            speakers.Children.Add(new TextBlock
            {
                Text = Se.Language.Main.DubbingSpeakers + ":",
                Foreground = EditorChrome.DimTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            });
            foreach (var actor in actors)
            {
                speakers.Children.Add(MakeSpeakerVoice(session, actor));
            }
        }

        void Refresh()
        {
            refreshTimer.Stop();
            RefreshHeader();
            RefreshSpeakers();
            RefreshSummary();
        }

        refreshTimer.Tick += (_, _) => Refresh();
        Refreshers.AddOrUpdate(grid, Refresh);

        void ScheduleRefresh()
        {
            refreshTimer.Stop();
            refreshTimer.Start();
        }

        // The grid's selection and this list follow each other.
        var syncing = false;
        list.SelectionChanged += (_, _) =>
        {
            if (!syncing && list.SelectedItem is SubtitleLineViewModel line && !ReferenceEquals(vm.SelectedSubtitle, line))
            {
                vm.SelectAndScrollToSubtitle(line);
            }
        };

        void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.SelectedSubtitle) && !ReferenceEquals(list.SelectedItem, vm.SelectedSubtitle))
            {
                syncing = true;
                try
                {
                    list.SelectedItem = vm.SelectedSubtitle;
                    if (vm.SelectedSubtitle != null)
                    {
                        list.ScrollIntoView(vm.SelectedSubtitle);
                    }
                }
                finally
                {
                    syncing = false;
                }
            }
        }

        void OnLineChanged(SubtitleLineViewModel line)
        {
            RefreshHeader();
            ScheduleRefresh();
        }

        void OnVoicesChanged()
        {
            UpdateRows();
            Refresh();
        }

        var watched = new List<SubtitleLineViewModel>();
        void OnSubtitlePropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(SubtitleLineViewModel.StartTime) or nameof(SubtitleLineViewModel.EndTime))
            {
                UpdateRows(); // a moved line changes how much room its neighbour has
                ScheduleRefresh();
            }
            else if (e.PropertyName is nameof(SubtitleLineViewModel.Text) or nameof(SubtitleLineViewModel.Actor))
            {
                ScheduleRefresh();
            }
        }

        void WatchLines()
        {
            foreach (var line in watched)
            {
                line.PropertyChanged -= OnSubtitlePropertyChanged;
            }

            watched.Clear();
            watched.AddRange(vm.Subtitles);
            foreach (var line in watched)
            {
                line.PropertyChanged += OnSubtitlePropertyChanged;
            }
        }

        void OnSubtitlesChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            WatchLines();
            UpdateRows();
            ScheduleRefresh();
        }

        grid.AttachedToVisualTree += async (_, _) =>
        {
            session.LineChanged += OnLineChanged;
            session.VoicesChanged += OnVoicesChanged;
            vm.PropertyChanged += OnVmPropertyChanged;
            vm.Subtitles.CollectionChanged += OnSubtitlesChanged;
            WatchLines();
            Refresh();
            OnVmPropertyChanged(vm, new PropertyChangedEventArgs(nameof(MainViewModel.SelectedSubtitle)));
            await session.TryRestoreFromSettingsAsync(GetActors(vm.Subtitles));
        };
        grid.DetachedFromVisualTree += (_, _) =>
        {
            refreshTimer.Stop();
            session.LineChanged -= OnLineChanged;
            session.VoicesChanged -= OnVoicesChanged;
            vm.PropertyChanged -= OnVmPropertyChanged;
            vm.Subtitles.CollectionChanged -= OnSubtitlesChanged;
            foreach (var line in watched)
            {
                line.PropertyChanged -= OnSubtitlePropertyChanged;
            }

            watched.Clear();
        };

        return grid;
    }

    /// <summary>The speakers of the lines, sorted.</summary>
    internal static List<string> GetActors(IEnumerable<SubtitleLineViewModel> lines)
    {
        return lines
            .Select(p => p.Actor?.Trim() ?? string.Empty)
            .Where(a => a.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(a => a, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Asks for the voices before a voicing run: the default voice when any of the lines has no
    /// speaker (or there is no default yet), then the cast when the file has speakers - both
    /// dialogs start from what was picked last time.
    /// </summary>
    internal static async Task<bool> PromptForVoicesAsync(MainViewModel vm, DubbingSession session, IReadOnlyCollection<SubtitleLineViewModel> lines)
    {
        var actors = GetActors(vm.Subtitles);
        var needsDefault = lines.Any(l => string.IsNullOrWhiteSpace(l.Actor)) || !session.HasVoice;
        if (needsDefault && !await vm.PickDubbingVoice())
        {
            return false;
        }

        return actors.Count == 0 || await vm.PickDubbingCast(actors);
    }

    /// <summary>
    /// The voices for voicing one line again: the ones already picked, else the ones remembered
    /// from last time, else the prompt.
    /// </summary>
    internal static async Task<bool> EnsureVoiceAsync(MainViewModel vm, DubbingSession session, SubtitleLineViewModel line)
    {
        if (session.GetVoice(line) != null)
        {
            return true;
        }

        await session.TryRestoreFromSettingsAsync(GetActors(vm.Subtitles));
        return session.GetVoice(line) != null || await PromptForVoicesAsync(vm, session, [line]);
    }

    /// <summary>A speaker chip with the voice it is voiced with.</summary>
    private static Control MakeSpeakerVoice(DubbingSession session, string actor)
    {
        var voice = session.ActorVoices.TryGetValue(actor, out var actorVoice) ? actorVoice : session.DefaultVoice;
        var label = new TextBlock
        {
            Text = voice == null
                ? string.Empty
                : actorVoice == null
                    ? Se.Language.Main.DubbingDefaultVoice
                    : voice.Engine.Name + ": " + voice.Label,
            Foreground = EditorChrome.DimTextBrush,
            FontSize = EditorChrome.ScaledFont(11),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 220,
        };

        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Margin = new Thickness(0, 2, 10, 2),
            Children = { MakeSpeakerChip(actor), label },
        };
    }

    private static Border MakeSpeakerChip(string actor)
    {
        var index = GetSpeakerColorIndex(actor);
        _speakerBackgrounds ??= SpeakerColors.Select(c => EditorChrome.Themed(c.Dark, c.Light)).ToArray();
        _speakerForegrounds ??= SpeakerColors.Select(c => EditorChrome.Themed(c.DarkText, c.LightText)).ToArray();
        return new Border
        {
            Background = _speakerBackgrounds[index],
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = actor,
                Foreground = _speakerForegrounds[index],
                FontSize = EditorChrome.ScaledFont(11),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 110,
            },
        };
    }

    /// <summary>The same speaker gets the same color in every run (string.GetHashCode is randomized per process).</summary>
    internal static int GetSpeakerColorIndex(string actor)
    {
        var hash = 0;
        foreach (var c in actor.ToUpperInvariant())
        {
            hash = unchecked(hash * 31 + c);
        }

        return (int)((uint)hash % (uint)SpeakerColors.Length);
    }

    /// <summary>Status dot, number and time, speaker, text, "too long" badge, and the line's buttons.</summary>
    private static Control MakeRow(MainViewModel vm, DubbingSession session, SubtitleLineViewModel line, List<Action> rowUpdaters)
    {
        var dot = new Border
        {
            Width = 9,
            Height = 9,
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(1.5),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        var time = new TextBlock
        {
            Foreground = EditorChrome.DimTextBrush,
            FontSize = EditorChrome.ScaledFont(11),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
            MinWidth = 78,
        };
        var speaker = new TextBlock
        {
            FontSize = EditorChrome.ScaledFont(10),
            FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var text = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var tooLong = new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(5, 0),
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = EditorChrome.Themed(Color.Parse("#501313"), Color.Parse("#FCEBEB")),
            Child = new TextBlock { Foreground = EditorChrome.ErrorTextBrush, FontSize = EditorChrome.ScaledFont(11) },
        };

        var playOriginal = MakeRowButton("▷", Se.Language.Main.DubbingPlayOriginal);
        var playDub = MakeRowButton("▶", Se.Language.Main.DubbingPlayDub);
        var revoice = MakeRowButton("⟳", Se.Language.Main.DubbingRevoice);
        var approve = MakeRowButton("✓", Se.Language.Main.DubbingApprove);
        approve.FontSize = EditorChrome.ScaledFont(16);
        approve.FontWeight = FontWeight.Bold;
        var approvedBackground = EditorChrome.Themed(Color.Parse("#237343"), Color.Parse("#146B38"));

        playOriginal.Click += (_, e) =>
        {
            e.Handled = true;
            session.StopPlayback();
            QcLayoutPanel.ApplyFix(vm, line, vm.PlaySelectedLinesWithoutLoopCommand);
        };
        playDub.Click += async (_, e) =>
        {
            e.Handled = true;
            vm.VideoPlayerControl?.VideoPlayer.Pause();
            try
            {
                await session.PlayClipAsync(line);
            }
            catch (Exception ex)
            {
                Se.LogError(ex, "Dubbing: playing a clip failed");
            }
        };
        revoice.Click += async (_, e) =>
        {
            e.Handled = true;
            if (await EnsureVoiceAsync(vm, session, line))
            {
                session.Enqueue([line]);
            }
        };
        approve.Click += (_, e) =>
        {
            e.Handled = true;
            session.ToggleApproved(line);
        };

        var rowButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Margin = new Thickness(0, 0, 6, 0),
            Children = { playOriginal, playDub, revoice, approve },
        };
        var dialogue = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { speaker, text },
        };
        var row = new DockPanel { Background = Brushes.Transparent };
        DockPanel.SetDock(rowButtons, Dock.Left);
        DockPanel.SetDock(dot, Dock.Left);
        DockPanel.SetDock(time, Dock.Left);
        DockPanel.SetDock(tooLong, Dock.Right);
        row.Children.Add(rowButtons);
        row.Children.Add(dot);
        row.Children.Add(time);
        row.Children.Add(tooLong);
        row.Children.Add(dialogue);

        void Update()
        {
            var status = session.GetStatus(line);
            var (fill, ring) = GetStatusBrushes(status);
            dot.Background = fill;
            dot.BorderBrush = ring;
            var tip = GetStatusText(session, line, status);

            var start = line.StartTime;
            time.Text = "#" + line.Number.ToString(CultureInfo.InvariantCulture) + "  " +
                        ((int)start.TotalMinutes).ToString("00", CultureInfo.InvariantCulture) + ":" +
                        start.Seconds.ToString("00", CultureInfo.InvariantCulture) + "." +
                        (start.Milliseconds / 100).ToString(CultureInfo.InvariantCulture);
            text.Text = DubbingSession.GetSpeakableText(line);
            text.Foreground = status == DubStatus.NotVoiced ? EditorChrome.DimTextBrush : EditorChrome.StrongTextBrush;

            var actor = line.Actor?.Trim() ?? string.Empty;
            var voice = session.GetVoice(line)?.Label ?? string.Empty;
            speaker.Text = actor.Length > 0 && voice.Length > 0 ? actor + " · " + voice : actor + voice;
            speaker.IsVisible = speaker.Text.Length > 0;
            _speakerForegrounds ??= SpeakerColors.Select(c => EditorChrome.Themed(c.DarkText, c.LightText)).ToArray();
            speaker.Foreground = actor.Length > 0
                ? _speakerForegrounds[GetSpeakerColorIndex(actor)]
                : EditorChrome.AccentBrush;
            ToolTip.SetTip(speaker, speaker.IsVisible ? speaker.Text : null);

            var index = vm.Subtitles.IndexOf(line);
            var next = index >= 0 && index + 1 < vm.Subtitles.Count ? vm.Subtitles[index + 1] : null;
            var overrun = session.GetOverrunSeconds(line, next);
            tooLong.IsVisible = overrun != null;
            if (overrun is { } seconds)
            {
                ((TextBlock)tooLong.Child!).Text = "+" + seconds.ToString("0.0", CultureInfo.CurrentCulture) + " s";
                var overrunText = string.Format(CultureInfo.CurrentCulture, Se.Language.Main.DubbingTooLongX, seconds.ToString("0.0", CultureInfo.CurrentCulture));
                ToolTip.SetTip(tooLong, overrunText);
                tip += Environment.NewLine + overrunText;
            }

            ToolTip.SetTip(dot, tip);
            var hasClip = session.GetClip(line) != null;
            playDub.IsEnabled = hasClip;
            approve.IsEnabled = status is DubStatus.Voiced or DubStatus.Approved;
            approve.Background = status == DubStatus.Approved ? approvedBackground : null;
            approve.Foreground = status == DubStatus.Approved ? Brushes.White : null;
            revoice.IsEnabled = status is not (DubStatus.Queued or DubStatus.Generating);
        }

        void OnSessionLineChanged(SubtitleLineViewModel changed)
        {
            if (ReferenceEquals(changed, line))
            {
                Update();
            }
        }

        void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(SubtitleLineViewModel.Text) or nameof(SubtitleLineViewModel.Actor)
                or nameof(SubtitleLineViewModel.Number) or nameof(SubtitleLineViewModel.StartTime))
            {
                Update();
            }
        }

        row.AttachedToVisualTree += (_, _) =>
        {
            session.LineChanged += OnSessionLineChanged;
            line.PropertyChanged += OnPropertyChanged;
            rowUpdaters.Add(Update);
            Update();
        };
        row.DetachedFromVisualTree += (_, _) =>
        {
            session.LineChanged -= OnSessionLineChanged;
            line.PropertyChanged -= OnPropertyChanged;
            rowUpdaters.Remove(Update);
        };

        return row;
    }

    internal static string GetStatusText(DubbingSession session, SubtitleLineViewModel line, DubStatus status)
    {
        return status switch
        {
            DubStatus.Queued => Se.Language.Main.DubbingStatusQueued,
            DubStatus.Generating => Se.Language.Main.DubbingStatusGenerating,
            DubStatus.Voiced => Se.Language.Main.DubbingStatusVoiced,
            DubStatus.Stale => Se.Language.Main.DubbingStatusStale,
            DubStatus.Approved => Se.Language.Main.DubbingStatusApproved,
            DubStatus.Failed => string.Format(CultureInfo.CurrentCulture, Se.Language.Main.DubbingStatusFailedX, session.GetError(line)),
            _ => Se.Language.Main.DubbingStatusNotVoiced,
        };
    }

    /// <summary>Fill and ring of the status dot: hollow while waiting, filled once there is a clip.</summary>
    private static (IBrush Fill, IBrush Ring) GetStatusBrushes(DubStatus status)
    {
        return status switch
        {
            DubStatus.Queued => (Brushes.Transparent, EditorChrome.AccentBrush),
            DubStatus.Generating => (EditorChrome.AccentSoftBrush, EditorChrome.AccentBrush),
            DubStatus.Voiced => (EditorChrome.AccentBrush, EditorChrome.AccentBrush),
            DubStatus.Stale => (EditorChrome.WarningTextBrush, EditorChrome.WarningTextBrush),
            DubStatus.Approved => (EditorChrome.SuccessTextBrush, EditorChrome.SuccessTextBrush),
            DubStatus.Failed => (EditorChrome.ErrorTextBrush, EditorChrome.ErrorTextBrush),
            _ => (Brushes.Transparent, EditorChrome.FaintTextBrush),
        };
    }

    private static Button MakeButton(string content, string tip)
    {
        var button = new Button
        {
            Content = content,
            Padding = new Thickness(8, 2),
            MinHeight = 0,
            FontSize = EditorChrome.ScaledFont(11),
            VerticalAlignment = VerticalAlignment.Center,
            [AutomationProperties.NameProperty] = tip,
        };
        ToolTip.SetTip(button, tip);
        return button;
    }

    private static Button MakeRowButton(string glyph, string tip)
    {
        var button = new Button
        {
            Content = glyph,
            Padding = new Thickness(6, 0),
            MinHeight = 0,
            MinWidth = 0,
            FontSize = EditorChrome.ScaledFont(11),
            VerticalAlignment = VerticalAlignment.Center,
            [AutomationProperties.NameProperty] = tip,
        };
        ToolTip.SetTip(button, tip);
        return button;
    }
}
