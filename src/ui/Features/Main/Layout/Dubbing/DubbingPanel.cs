using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Icon = Optris.Icons.Avalonia.Icon;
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
            SelectionMode = SelectionMode.Multiple,
            [AutomationProperties.NameProperty] = Se.Language.Main.DubbingTitle,
        };

        var summary = new TextBlock
        {
            Foreground = EditorChrome.DimTextBrush,
            FontSize = EditorChrome.ScaledFont(11),
            Margin = new Thickness(8, 4, 8, 6),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var progress = new ProgressBar
        {
            Minimum = 0,
            Maximum = 1,
            Height = 4,
            MinHeight = 4,
            Margin = new Thickness(8, 4, 8, 0),
            IsVisible = false,
        };
        var footer = new StackPanel { Children = { progress, summary } };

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
        grid.Add(footer, 3, 0);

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

        pickVoice.Click += async (_, _) => await PromptForVoicesAsync(vm, vm.Subtitles);
        voiceAll.Click += async (_, _) => await VoiceLinesAsync(vm, session, GetLinesNeedingVoicing(vm, session));
        var contextMenu = MakeContextMenu(vm, session, list);
        list.ContextFlyout = contextMenu;
        AttachContextClick(list, OperatingSystem.IsMacOS(), () => FillContextMenu(contextMenu, vm, session, list));
        // In undocked mode the tool windows are topmost while SE is active, which would cover the menu.
        WindowService.SuspendUndockedTopmostWhileOpen(contextMenu);
        stop.Click += (_, _) => session.Stop();

        var refreshTimer = new DispatcherTimer { Interval = RefreshDelay };

        // While voicing, the bar and the "line x of y" text tick on their own, as one line from a
        // slow engine can take many seconds without anything else changing.
        var progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

        void RefreshProgress()
        {
            progress.IsVisible = session.IsBusy;
            if (!session.IsBusy)
            {
                return;
            }

            var now = DateTime.UtcNow;
            progress.Value = session.GetProgress(now);
            var generating = session.GeneratingLine;
            summary.Text = string.Format(
                CultureInfo.CurrentCulture,
                Se.Language.Main.DubbingVoicingLineXOfYZ,
                Math.Min(session.BatchDone + 1, session.BatchTotal),
                session.BatchTotal,
                generating?.Number ?? 0,
                (int)session.GeneratingElapsed(now).TotalSeconds);
        }

        progressTimer.Tick += (_, _) => RefreshProgress();

        void RefreshHeader()
        {
            voiceLabel.Text = session.HasVoice
                ? session.DefaultVoice!.Engine.Name + " · " + session.DefaultVoice.Label + (session.DefaultVoice.Language != null ? " (" + session.DefaultVoice.Language + ")" : string.Empty)
                : Se.Language.Main.DubbingNoVoice;
            stop.IsVisible = session.IsBusy;
        }

        void RefreshSummary()
        {
            if (session.IsBusy)
            {
                RefreshProgress();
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
            RefreshProgress();
            ScheduleRefresh();
        }

        void OnBusyChanged()
        {
            if (session.IsBusy)
            {
                progressTimer.Start();
            }
            else
            {
                progressTimer.Stop();
            }

            Refresh();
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
            session.BusyChanged += OnBusyChanged;
            if (session.IsBusy)
            {
                progressTimer.Start();
            }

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
            progressTimer.Stop();
            session.LineChanged -= OnLineChanged;
            session.VoicesChanged -= OnVoicesChanged;
            session.BusyChanged -= OnBusyChanged;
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
    /// Asks for the voices before every voicing: always the engine and voice, then the cast when
    /// any of the lines has a speaker - both dialogs start from what was picked last time.
    /// </summary>
    internal static async Task<bool> PromptForVoicesAsync(MainViewModel vm, IReadOnlyCollection<SubtitleLineViewModel> lines)
    {
        if (!await vm.PickDubbingVoice())
        {
            return false;
        }

        var actors = GetActors(vm.Subtitles);
        return actors.Count == 0 || !lines.Any(l => !string.IsNullOrWhiteSpace(l.Actor)) || await vm.PickDubbingCast(actors);
    }

    /// <summary>Prompts for the voices, then voices the lines (again).</summary>
    private static async Task VoiceLinesAsync(MainViewModel vm, DubbingSession session, IReadOnlyCollection<SubtitleLineViewModel> lines)
    {
        if (lines.Count > 0 && await PromptForVoicesAsync(vm, lines))
        {
            session.Enqueue(lines);
        }
    }

    /// <summary>The lines that need voicing: never voiced, changed since, or failed.</summary>
    private static List<SubtitleLineViewModel> GetLinesNeedingVoicing(MainViewModel vm, DubbingSession session)
    {
        return vm.Subtitles.Where(p => !p.IsReferenceOnly && session.NeedsVoicing(p)).ToList();
    }

    /// <summary>
    /// The script's right-click menu, fitted to the selected lines: play, voice, approve, delete the
    /// dub, the run as a whole, and copying the script. The items are filled in before the menu is
    /// shown (see <see cref="FillContextMenu"/>) - items added in Opening come too late on macOS,
    /// where the menu then shows as a tiny empty box.
    /// </summary>
    internal static MenuFlyout MakeContextMenu(MainViewModel vm, DubbingSession session, ListBox list)
    {
        var flyout = new MenuFlyout();
        FillContextMenu(flyout, vm, session, list);
        // Keeps the items current for a menu opened without a click (the keyboard's menu key).
        list.SelectionChanged += (_, _) => FillContextMenu(flyout, vm, session, list);
        return flyout;
    }

    internal static void FillContextMenu(MenuFlyout flyout, MainViewModel vm, DubbingSession session, ListBox list)
    {
        flyout.Items.Clear();
        var selected = list.SelectedItems?.OfType<SubtitleLineViewModel>()
            .OrderBy(l => vm.Subtitles.IndexOf(l))
            .ToList() ?? [];
        foreach (var item in BuildContextMenuItems(vm, session, list, selected))
        {
            flyout.Items.Add(item);
        }
    }

    /// <summary>
    /// Opens the script's menu on right-click, and on macOS also on Ctrl+Click, the way the subtitle
    /// grid does: the menu is shown when the button comes up, in the tunnel phase so the list items
    /// can't swallow the click first (on macOS the list does not reliably open its ContextFlyout by
    /// itself). Like a right-click elsewhere, the line under the pointer is selected unless it is
    /// already part of the selection.
    /// </summary>
    internal static void AttachContextClick(ListBox list, bool isMac, Action? beforeShow = null)
    {
        bool IsMacCtrlClick(KeyModifiers modifiers) =>
            isMac && modifiers.HasFlag(KeyModifiers.Control) && !modifiers.HasFlag(KeyModifiers.Shift) && !modifiers.HasFlag(KeyModifiers.Meta);

        var menuClick = false;
        list.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            var properties = e.GetCurrentPoint(list).Properties;
            var ctrlClick = properties.IsLeftButtonPressed && IsMacCtrlClick(e.KeyModifiers);
            menuClick = properties.IsRightButtonPressed || ctrlClick;
            if (!menuClick)
            {
                return;
            }

            if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is SubtitleLineViewModel line &&
                list.SelectedItems?.Contains(line) != true)
            {
                list.SelectedItem = line;
            }

            if (ctrlClick)
            {
                e.Handled = true; // not a selection gesture
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        list.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (!menuClick)
            {
                return;
            }

            menuClick = false;
            if (list.ContextFlyout is MenuFlyout flyout &&
                (e.InitialPressMouseButton == MouseButton.Right || (e.InitialPressMouseButton == MouseButton.Left && IsMacCtrlClick(e.KeyModifiers))))
            {
                beforeShow?.Invoke();
                flyout.ShowAt(list, showAtPointer: true);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    internal static List<Control> BuildContextMenuItems(MainViewModel vm, DubbingSession session, Visual owner, List<SubtitleLineViewModel> selected)
    {
        var items = new List<Control>();
        var first = selected.FirstOrDefault();
        var voiced = selected.Where(l => session.GetStatus(l) is DubStatus.Voiced or DubStatus.Approved).ToList();
        var speakable = selected.Where(l => !string.IsNullOrEmpty(DubbingSession.GetSpeakableText(l))).ToList();

        if (first != null)
        {
            items.Add(MakeMenuItem(Se.Language.Main.DubbingMenuPlayOriginal, IconNames.PlayBox, true, () =>
            {
                session.StopPlayback();
                QcLayoutPanel.ApplyFix(vm, first, vm.PlaySelectedLinesWithoutLoopCommand);
            }));
            items.Add(MakeMenuItem(Se.Language.Main.DubbingMenuPlayDub, IconNames.PlayCircle, session.GetClip(first) != null, async () =>
            {
                vm.VideoPlayerControl?.VideoPlayer.Pause();
                try
                {
                    await session.PlayClipAsync(first);
                }
                catch (Exception ex)
                {
                    Se.LogError(ex, "Dubbing: playing a clip failed");
                }
            }));
            items.Add(new Separator());

            items.Add(MakeMenuItem(
                string.Format(CultureInfo.CurrentCulture, Se.Language.Main.DubbingMenuVoiceXLines, speakable.Count),
                IconNames.Microphone,
                speakable.Count > 0,
                () => _ = VoiceLinesAsync(vm, session, speakable)));

            var allApproved = voiced.Count > 0 && voiced.All(l => session.GetStatus(l) == DubStatus.Approved);
            items.Add(MakeMenuItem(
                allApproved ? Se.Language.Main.DubbingMenuRemoveApproval : Se.Language.Main.DubbingMenuApprove,
                IconNames.CheckCircle,
                voiced.Count > 0,
                () => session.SetApproved(voiced, !allApproved)));

            var withClip = selected.Where(l => session.GetClip(l) != null || session.GetStatus(l) == DubStatus.Failed).ToList();
            items.Add(MakeMenuItem(Se.Language.Main.DubbingMenuDeleteDub, IconNames.Trash, withClip.Count > 0, () => session.DeleteClips(withClip)));
            items.Add(new Separator());
        }

        var needing = GetLinesNeedingVoicing(vm, session);
        items.Add(MakeMenuItem(Se.Language.Main.DubbingVoiceNewAndChanged, IconNames.Refresh, needing.Count > 0, () => _ = VoiceLinesAsync(vm, session, needing)));
        items.Add(MakeMenuItem(Se.Language.Main.DubbingVoiceDotDotDot, IconNames.AccountVoice, true, () => _ = PromptForVoicesAsync(vm, vm.Subtitles)));
        if (session.IsBusy)
        {
            items.Add(MakeMenuItem(Se.Language.Main.DubbingStop, IconNames.Stop, true, session.Stop));
        }

        if (first != null)
        {
            items.Add(new Separator());
            items.Add(MakeMenuItem(Se.Language.Main.DubbingMenuCopyScript, IconNames.Copy, true, async () =>
            {
                await ClipboardHelper.SetTextAsync(owner, FormatScript(selected));
            }));
        }

        return items;
    }

    /// <summary>The lines as a script to read from: "Speaker: text", one line each.</summary>
    internal static string FormatScript(IEnumerable<SubtitleLineViewModel> lines)
    {
        return string.Join(Environment.NewLine, lines
            .Select(l => (Actor: l.Actor?.Trim() ?? string.Empty, Text: DubbingSession.GetSpeakableText(l)))
            .Where(l => l.Text.Length > 0)
            .Select(l => l.Actor.Length > 0 ? l.Actor + ": " + l.Text : l.Text));
    }

    private static MenuItem MakeMenuItem(string header, string icon, bool isEnabled, Action click)
    {
        var item = new MenuItem
        {
            Header = header,
            IsEnabled = isEnabled,
            Icon = new Icon { Value = icon, VerticalAlignment = VerticalAlignment.Center },
        };
        item.Click += (_, _) => click();
        return item;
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

    /// <summary>
    /// Fills a row's speaker line: the actor in their speaker color, then the engine and voice in a
    /// dimmer color, e.g. "Anna · Kokoro: af_heart". Returns the whole line as plain text.
    /// </summary>
    internal static string SetSpeakerLine(TextBlock speaker, string? actor, DubVoice? voice)
    {
        actor = actor?.Trim() ?? string.Empty;
        var voiceText = voice == null ? string.Empty : voice.Engine.Name + ": " + voice.Label;
        var inlines = speaker.Inlines ??= new InlineCollection();
        inlines.Clear();
        if (actor.Length > 0)
        {
            _speakerForegrounds ??= SpeakerColors.Select(c => EditorChrome.Themed(c.DarkText, c.LightText)).ToArray();
            inlines.Add(new Run(actor) { Foreground = _speakerForegrounds[GetSpeakerColorIndex(actor)], FontWeight = FontWeight.SemiBold });
        }

        if (voiceText.Length > 0)
        {
            inlines.Add(new Run((actor.Length > 0 ? " · " : string.Empty) + voiceText)
            {
                Foreground = EditorChrome.DimTextBrush,
                FontWeight = FontWeight.Normal,
            });
        }

        return actor.Length > 0 && voiceText.Length > 0 ? actor + " · " + voiceText : actor + voiceText;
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
            await VoiceLinesAsync(vm, session, [line]);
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
        var busy = new ProgressBar
        {
            IsIndeterminate = true,
            Height = 3,
            MinHeight = 3,
            Margin = new Thickness(0, 2, 0, 0),
            IsVisible = false,
        };
        var dialogue = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { speaker, text, busy },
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

            var speakerText = SetSpeakerLine(speaker, line.Actor, session.GetVoice(line));
            speaker.IsVisible = speakerText.Length > 0;
            ToolTip.SetTip(speaker, speaker.IsVisible ? speakerText : null);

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
            busy.IsVisible = status == DubStatus.Generating;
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
        if (Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(button, tip);
        }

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
        if (Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(button, tip);
        }

        return button;
    }
}
