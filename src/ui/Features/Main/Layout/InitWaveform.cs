using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Controls;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Optris.Icons.Avalonia;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using MenuItem = Avalonia.Controls.MenuItem;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

public class InitWaveform
{
    public class SortedControl
    {
        public int Sort { get; set; }
        public int LeftMargin { get; set; }
        public int RightMargin { get; set; }
        public Control? Control { get; set; }
    }

    // Layout positions store the waveform height without the optional rows.
    internal static readonly AttachedProperty<TimelineTracks?> TracksProperty =
        AvaloniaProperty.RegisterAttached<RowDefinition, TimelineTracks?>("Tracks", typeof(InitWaveform));

    /// <summary>
    /// The layouts give the waveform a fixed-height row sized for the waveform alone. With the
    /// track rows on top that row grows by their height, and keeps following them when they are
    /// regrouped or the thumbnails are switched off, so the waveform keeps its height.
    /// A waveform in a star-sized row (or an undocked window) has no
    /// fixed row to grow and simply shares its space.
    /// </summary>
    private static void GrowContainingRowWithTracks(MainViewModel vm, Grid waveformGrid, TimelineTracks tracks)
    {
        RowDefinition? row = null;
        var grown = false;

        void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            waveformGrid.AttachedToVisualTree -= OnAttached;

            // The layouts set the row height right after adding the waveform, so wait for that.
            Dispatcher.UIThread.Post(() =>
            {
                row = FindFixedHeightRow(vm, waveformGrid);
                if (row != null && !grown)
                {
                    grown = true;
                    row.SetValue(TracksProperty, tracks);
                    row.Height = new GridLength(row.Height.Value + tracks.VisibleHeight, GridUnitType.Pixel);
                }
            });
        }

        waveformGrid.AttachedToVisualTree += OnAttached;
        tracks.LayoutHeightChanged += delta =>
        {
            if (row is { Height.IsAbsolute: true })
            {
                row.Height = new GridLength(Math.Max(tracks.VisibleHeight + 40, row.Height.Value + delta), GridUnitType.Pixel);
            }
        };
    }

    /// <summary>
    /// The nearest fixed-height grid row holding <paramref name="control"/>, looking no further
    /// out than the main window's content grid.
    /// </summary>
    private static RowDefinition? FindFixedHeightRow(MainViewModel vm, Control control)
    {
        var child = control;
        while (child.Parent is Control parent && child != vm.ContentGrid)
        {
            if (parent is Grid grid && grid.RowDefinitions.Count > 0)
            {
                var row = grid.RowDefinitions[Math.Clamp(Grid.GetRow(child), 0, grid.RowDefinitions.Count - 1)];
                if (row.Height.IsAbsolute)
                {
                    return row;
                }
            }

            child = parent;
        }

        return null;
    }

    public static Grid MakeWaveform(MainViewModel vm)
    {
        TimelineTracks? timelineTracks = null;
        var languageHints = Se.Language.Main.Waveform;
        var settings = Se.Settings.Waveform;
        var showSubtitleRows = settings.ShowTimelineTracks;
        var shortcuts = ShortcutsMain.GetUsedShortcuts(vm);

        // Create main layout grid
        var mainGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto"),
            Margin = new Thickness(8, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN, // Auto height
        };

        // waveform area
        //
        // The renderer is a property of the control's type (see SkiaAudioVisualizer), so turning
        // the setting on or off has to replace the control - the existing one is otherwise reused
        // across layout rebuilds. The loaded audio moves across with it, or the waveform would sit
        // empty until the user reopened the video.
        AudioVisualizer? previousVisualizer = null;
        if (vm.AudioVisualizer != null && vm.AudioVisualizer is SkiaAudioVisualizer != settings.UseSkiaRenderer)
        {
            previousVisualizer = vm.AudioVisualizer;
            previousVisualizer.RemoveControlFromParent();
            vm.AudioVisualizer = null;
        }

        if (vm.AudioVisualizer == null)
        {
            vm.AudioVisualizer = settings.UseSkiaRenderer ? new SkiaAudioVisualizer() : new AudioVisualizer();
            vm.AudioVisualizer.DrawGridLines = settings.DrawGridLines;
            WaveformColors.Current.ApplyTo(vm.AudioVisualizer);
            vm.AudioVisualizer.EmptyBackgroundTile = UiTheme.GetThemeArt(UiTheme.WaveformBackgroundFileName);
            vm.AudioVisualizer.InvertMouseWheel = settings.InvertMouseWheel;
            vm.AudioVisualizer.VerticalAlignment = VerticalAlignment.Stretch;
            vm.AudioVisualizer.Height = double.NaN; // Auto height
            vm.AudioVisualizer.WaveformDrawStyle = GetWaveformDrawStyle(settings.WaveformDrawStyle);
            vm.AudioVisualizer.MinGapSeconds = Se.Settings.General.MinimumBetweenLines.GetMilliseconds() / 1000.0;
            vm.AudioVisualizer.MovesSameTimeLinesTogether = () => vm.IsFormatAssa;
            vm.AudioVisualizer.FocusOnMouseOver = settings.FocusOnMouseOver;
            vm.AudioVisualizer.IsReadOnly = Se.Settings.General.LockTimeCodes;
            vm.AudioVisualizer.WaveformHeightPercentage = settings.SpectrogramCombinedWaveformHeight;
            if (settings.RememberZoom)
            {
                vm.AudioVisualizer.ZoomFactor = Math.Clamp(settings.ZoomFactor, AudioVisualizer.MinZoomFactor, AudioVisualizer.MaxZoomFactor);
                vm.AudioVisualizer.VerticalZoomFactor = Math.Clamp(settings.VerticalZoomFactor, AudioVisualizer.MinZoomFactor, AudioVisualizer.MaxZoomFactor);
            }
            // The toggle may have been pressed in a layout without a waveform; a waveform
            // built later must come up on the same side of it as the video preview, or the
            // two previews show different texts (see SetOriginalTextInPreview).
            vm.AudioVisualizer.ShowOriginalText = vm.ShowOriginalTextInPreview;
            vm.AudioVisualizer.ShowOriginalSubtitleOverlay = settings.ShowOriginalSubtitle;
            vm.AudioVisualizer.EditOriginalTimeCodes = vm.IsWaveformEditingOriginal;
            vm.AudioVisualizer.GetOriginalRows = () => vm.Subtitles;
            vm.AudioVisualizer.HasOriginalLine = vm.HasOriginalLine;
            vm.AudioVisualizer.SetOriginalTimeCodes = vm.SetRowOriginalTimeCodes;
            vm.AudioVisualizer.SelectOriginalRow = vm.SelectAndScrollToSubtitle;

            vm.AudioVisualizer.GetIsVideoPlaying = () => vm.GetVideoPlayerControl()?.IsPlaying == true;
            vm.AudioVisualizer.GetFrameGridOffsetSeconds = () => vm.FrameGridOffsetSeconds;
            vm.AudioVisualizer.GetExactFrameGrid = () => vm.ExactFrameGrid;
            vm.AudioVisualizer.OnNewSelectionInsert += vm.AudioVisualizerOnNewSelectionInsert;
            vm.AudioVisualizer.OnVideoPositionChanged += vm.AudioVisualizerOnVideoPositionChanged;
            vm.AudioVisualizer.OnDragEnded += vm.AudioVisualizerOnDragEnded;
            vm.AudioVisualizer.OnToggleSelection += vm.AudioVisualizerOnToggleSelection;
            vm.AudioVisualizer.OnPrimarySingleClicked += vm.AudioVisualizerOnPrimarySingleClicked;
            vm.AudioVisualizer.OnPrimaryDoubleClicked += vm.AudioVisualizerOnPrimaryDoubleClicked;
            vm.AudioVisualizer.OnDeletePressed += vm.AudioVisualizerOnDeletePressed;
            vm.AudioVisualizer.PointerReleased += vm.ControlMacPointerReleased;
            vm.AudioVisualizer.OnSelectRequested += vm.AudioVisualizerSelectRequested;
            vm.AudioVisualizer.OnSetStartAndOffsetTheRest += vm.AudioVisualizerSetStartAndOffsetTheRest;
            vm.AudioVisualizer.OnGenerateWaveformRequested += vm.AudioVisualizerOnGenerateWaveformRequested;
            vm.AudioVisualizer.OnUseEmptyWaveformRequested += vm.AudioVisualizerOnUseEmptyWaveformRequested;

            vm.AudioVisualizer.FlyoutMenuOpening += vm.AudioVisualizerFlyoutMenuOpening;

            if (previousVisualizer != null)
            {
                CarryOverWaveformState(previousVisualizer, vm.AudioVisualizer);
                vm.UpdateWaveformOriginalSubtitleCues(vm.AudioVisualizer);
            }
        }
        else
        {
            vm.AudioVisualizer.RemoveControlFromParent();
        }

        // With the track rows on top, the subtitle text lives in its own row; the control is
        // reused across layouts, so this is set on every build, not only on creation.
        vm.AudioVisualizer.ShowParagraphText = !showSubtitleRows;
        vm.AudioVisualizer.BlurText = UiUtil.HideTexts;

        // The waveform is a focusable custom control with no text content, so without an
        // accessible name screen readers announce it as a bare generic Avalonia control (#12087).
        AutomationProperties.SetName(vm.AudioVisualizer, Se.Language.General.Waveform);

        MakeWaveformContextMenu();

        void MakeWaveformContextMenu()
        {
            // Rebuild the menu whenever the layout is rebuilt so a language change refreshes its text.
            var flyout = new MenuFlyout();

            // Shown only over the placeholder time line (no waveform generated yet, #16710).
            var generateWaveformMenuItem = new MenuItem
            {
                Name = nameof(Se.Language.Main.GenerateWaveform),
                Header = Se.Language.Main.GenerateWaveform,
            };
            generateWaveformMenuItem.Click += (_, _) => vm.AudioVisualizerOnGenerateWaveformRequested(vm.AudioVisualizer, EventArgs.Empty);
            flyout.Items.Add(generateWaveformMenuItem);
            vm.MenuItemAudioVisualizerGenerateWaveform = generateWaveformMenuItem;
            var generateWaveformSeparator = new Separator();
            flyout.Items.Add(generateWaveformSeparator);
            vm.MenuItemAudioVisualizerGenerateWaveformSeparator = generateWaveformSeparator;

            var insertSelectionMenuItem = new MenuItem
            {
                Header = Se.Language.General.InsertNewSelection,
                Command = vm.WaveformInsertNewSelectionCommand,
            };
            flyout.Items.Add(insertSelectionMenuItem);
            vm.MenuItemAudioVisualizerInsertNewSelection = insertSelectionMenuItem;

            var pasteSelectionMenuItem = new MenuItem
            {
                Header = Se.Language.General.PasteNewSelection,
                Command = vm.WaveformNewSelectionPasteFromClipboardCommand,
            };
            flyout.Items.Add(pasteSelectionMenuItem);
            vm.MenuItemAudioVisualizerPasteNewSelection = pasteSelectionMenuItem;

            var speechToTextNewSelectionMenuItem = new MenuItem
            {
                Header = Se.Language.Waveform.SpeechToTextNewSelectionDotDotDot,
                Command = vm.WaveformSpeechToTextNewSelectionCommand,
            };
            flyout.Items.Add(speechToTextNewSelectionMenuItem);
            vm.MenuItemAudioVisualizerSpeechToTextNewSelection = speechToTextNewSelectionMenuItem;

            var videoOcrNewSelectionMenuItem = new MenuItem
            {
                Header = Se.Language.Waveform.VideoOcrNewSelectionDotDotDot,
                Command = vm.WaveformVideoOcrNewSelectionCommand,
            };
            flyout.Items.Add(videoOcrNewSelectionMenuItem);
            vm.MenuItemAudioVisualizerVideoOcrNewSelection = videoOcrNewSelectionMenuItem;

            var insertNewMenuItem = new MenuItem
            {
                Header = Se.Language.General.InsertAtPositionAndFocusTextBox,
                Command = vm.WaveformInsertAtPositionAndFocusTextBoxCommand,
            };
            flyout.Items.Add(insertNewMenuItem);
            vm.MenuItemAudioVisualizerInsertAtPosition = insertNewMenuItem;

            var pasteFromClipboardMenuItem = new MenuItem
            {
                Header = Se.Language.General.WaveformPasteFromClipboard,
                Command = vm.WaveformPasteFromClipboardCommand,
            };
            flyout.Items.Add(pasteFromClipboardMenuItem);
            vm.MenuItemAudioVisualizerPasteFromClipboardMenuItem = pasteFromClipboardMenuItem;

            var insertSubtitleFileAtPositionMenuItem = new MenuItem
            {
                Header = Se.Language.General.InsertSubtitleFileAtVideoPositionDotDotDot,
                Command = vm.InsertSubtitleFileAtVideoPositionCommand,
            };
            flyout.Items.Add(insertSubtitleFileAtPositionMenuItem);
            vm.MenuIteminsertSubtitleFileAtPositionMenuItem = insertSubtitleFileAtPositionMenuItem;

            var deleteAtPositionMenuItem = new MenuItem
            {
                Header = Se.Language.General.DeleteAtPosition,
                Command = vm.WaveformDeleteAtPositionCommand,
            };
            flyout.Items.Add(deleteAtPositionMenuItem);
            vm.MenuItemAudioVisualizerDeleteAtPosition = deleteAtPositionMenuItem;

            // Add menu items with commands
            var deleteMenuItem = new MenuItem
            {
                Header = Se.Language.General.Delete,
                Command = vm.DeleteSelectedLinesCommand
            };
            flyout.Items.Add(deleteMenuItem);
            vm.MenuItemAudioVisualizerDelete = deleteMenuItem;

            var insertBeforeMenuItem = new MenuItem
            {
                Header = Se.Language.General.InsertBefore,
                Command = vm.InsertLineBeforeCommand
            };
            flyout.Items.Add(insertBeforeMenuItem);
            vm.MenuItemAudioVisualizerInsertBefore = insertBeforeMenuItem;

            var insertAfterMenuItem = new MenuItem
            {
                Header = Se.Language.General.InsertAfter,
                Command = vm.InsertLineAfterCommand
            };
            flyout.Items.Add(insertAfterMenuItem);
            vm.MenuItemAudioVisualizerInsertAfter = insertAfterMenuItem;

            var copyMenuItem = new MenuItem
            {
                Header = Se.Language.General.CopySubtitle,
                Command = vm.WaveformCopyToClipboardCommand,
            };
            flyout.Items.Add(copyMenuItem);
            vm.MenuItemAudioVisualizerCopy = copyMenuItem;

            var copyTextMenuItem = new MenuItem
            {
                Header = Se.Language.General.CopyTextOnly,
                Command = vm.WaveformCopyTextToClipboardCommand,
            };
            flyout.Items.Add(copyTextMenuItem);
            vm.MenuItemAudioVisualizerCopyText = copyTextMenuItem;

            var separator1 = new Separator();
            flyout.Items.Add(separator1);
            vm.MenuItemAudioVisualizerSeparator1 = separator1;

            var splitMenuItem = new MenuItem
            {
                Header = Se.Language.General.SplitLine,
                Command = vm.SplitCommand,
            };
            flyout.Items.Add(splitMenuItem);
            vm.MenuItemAudioVisualizerSplit = splitMenuItem;

            var splitAtPositionMenuItem = new MenuItem
            {
                Header = Se.Language.General.SplitLineAtWaveformPosition,
                Command = vm.SplitAtPositionInWaveformCommand,
            };
            flyout.Items.Add(splitAtPositionMenuItem);
            vm.MenuItemAudioVisualizerSplitAtPosition = splitAtPositionMenuItem;

            var MergeWithPreviousMenuItem = new MenuItem
            {
                Header = Se.Language.General.MergeBefore,
                Command = vm.MergeWithLineBeforeCommand,
            };
            flyout.Items.Add(MergeWithPreviousMenuItem);
            vm.MenuItemAudioVisualizerMergeWithPrevious = MergeWithPreviousMenuItem;

            var MergeWithNextMenuItem = new MenuItem
            {
                Header = Se.Language.General.MergeAfter,
                Command = vm.MergeWithLineAfterCommand,
            };
            flyout.Items.Add(MergeWithNextMenuItem);
            vm.MenuItemAudioVisualizerMergeWithNext = MergeWithNextMenuItem;

            flyout.Items.Add(new Separator());

            var menuItemFilterByLayer = new MenuItem
            {
                Header = Se.Language.General.FilterByLayer,
                Command = vm.ShowPickLayerFilterCommand,
            }.BindIsVisible(vm, nameof(vm.IsFormatAssa));
            flyout.Items.Add(menuItemFilterByLayer);

            var menuItemGuessTimeCodes = new MenuItem
            {
                Header = Se.Language.Waveform.GuessTimeCodesDotDotDot,
                Command = vm.ShowWaveformGuessTimeCodesCommand,
            };
            flyout.Items.Add(menuItemGuessTimeCodes);
            vm.MenuItemAudioVisualizerGuessTimeCodes = menuItemGuessTimeCodes;

            var menuItemAddShotChange = new MenuItem
            {
                Header = Se.Language.Waveform.ToggleShotChange,
                Command = vm.ToggleShotChangesAtVideoPositionCommand,
            };
            flyout.Items.Add(menuItemAddShotChange);

            var menuItemToggleChapter = new MenuItem
            {
                Header = Se.Language.Video.Chapters.ToggleChapterAtVideoPosition,
                Command = vm.ToggleChapterAtVideoPositionCommand,
            };
            flyout.Items.Add(menuItemToggleChapter);

            var menuItemSeekSilence = new MenuItem
            {
                Header = Se.Language.Waveform.SeekSilenceDotDotDot,
                Command = vm.ShowWaveformSeekSilenceCommand,
            };
            flyout.Items.Add(menuItemSeekSilence);
            vm.MenuItemAudioVisualizerSeekSilence = menuItemSeekSilence;

            var menuItemExtractAudio = new MenuItem
            {
                Header = Se.Language.Waveform.ExtractAudioDotDotDot,
                Command = vm.WaveformExtractAudioCommand,
            };
            flyout.Items.Add(menuItemExtractAudio);
            vm.MenuItemAudioVisualizerExtractAudio = menuItemExtractAudio;

            vm.MenuItemAudioVisualizerReplaceAudio = new MenuItem
            {
                Header = Se.Language.Waveform.ReplaceAudio + "...",
                Command = vm.WaveformReplaceAudioCommand,
            };
            flyout.Items.Add(vm.MenuItemAudioVisualizerReplaceAudio);

            // "Clone voice to" - takes the audio under the selected line and imports it into a
            // cloning engine's voices, so a voice heard in the video can be used for dubbing
            // without first exporting a clip by hand and hunting for it in the TTS window
            // (#13698). One sub item per engine that can clone; the list is the catalog's, so a
            // hidden or new engine needs no change here.
            var menuItemCloneVoice = new MenuItem
            {
                Header = Se.Language.Waveform.CloneVoiceTo,
            };
            foreach (var engine in TtsEngineCatalog.CreateVoiceCloningEngines())
            {
                menuItemCloneVoice.Items.Add(new MenuItem
                {
                    Header = engine.Name,
                    Command = vm.WaveformCloneVoiceToEngineCommand,
                    CommandParameter = engine,
                });
            }

            flyout.Items.Add(menuItemCloneVoice);
            vm.MenuItemAudioVisualizerCloneVoice = menuItemCloneVoice;

            var menuItemSpeechToTextSelectedLines = new MenuItem
            {
                Header = Se.Language.Waveform.SpeechToTextSelectedLinesDotDotDot,
                Command = vm.SpeechToTextSelectedLinesCommand,
            };
            flyout.Items.Add(menuItemSpeechToTextSelectedLines);
            vm.MenuItemAudioVisualizerSpeechToTextSelectedLines = menuItemSpeechToTextSelectedLines;

            var showOriginalSubtitleMenuItem = new MenuItem
            {
                Name = nameof(Se.Language.Waveform.ShowOriginalSubtitle),
                Header = Se.Language.Waveform.ShowOriginalSubtitle,
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = settings.ShowOriginalSubtitle,
            }.BindIsVisible(vm, nameof(vm.ShowColumnOriginalText));
            showOriginalSubtitleMenuItem.Click += (_, _) =>
            {
                settings.ShowOriginalSubtitle = showOriginalSubtitleMenuItem.IsChecked;
                vm.AudioVisualizer.ShowOriginalSubtitleOverlay = showOriginalSubtitleMenuItem.IsChecked;
                vm.UpdateWaveformOriginalSubtitleCues(vm.AudioVisualizer);
            };
            flyout.Items.Add(showOriginalSubtitleMenuItem);

            var editOriginalTimingMenuItem = new MenuItem
            {
                Name = nameof(Se.Language.Waveform.EditOriginalTiming),
                Header = Se.Language.Waveform.EditOriginalTiming,
                ToggleType = MenuItemToggleType.CheckBox,
                DataContext = vm,
                [!MenuItem.IsCheckedProperty] = new Binding(nameof(vm.IsWaveformEditingOriginal)) { Mode = BindingMode.TwoWay },
            }.BindIsVisible(vm, nameof(vm.ShowColumnOriginalText));
            flyout.Items.Add(editOriginalTimingMenuItem);

            var showTimelineTracksMenuItem = new MenuItem
            {
                Name = nameof(Se.Language.Waveform.ShowTimelineTracks),
                Header = Se.Language.Waveform.ShowTimelineTracks,
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = settings.ShowTimelineTracks,
            };
            showTimelineTracksMenuItem.Click += (_, _) => vm.ToggleWaveformTimelineTracks();
            flyout.Items.Add(showTimelineTracksMenuItem);

            var thumbnails = new MenuItem
            {
                Name = nameof(Se.Language.Waveform.TimelineShowThumbnails),
                Header = Se.Language.Waveform.TimelineShowThumbnails,
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = settings.TimelineShowThumbnails,
            };
            thumbnails.Click += (_, _) =>
            {
                settings.TimelineShowThumbnails = !settings.TimelineShowThumbnails;
                thumbnails.IsChecked = settings.TimelineShowThumbnails;
                if (showSubtitleRows && timelineTracks != null)
                {
                    timelineTracks.ShowVideoRow = settings.TimelineShowThumbnails;
                }
                else
                {
                    vm.RebuildLayoutPreservingPositions();
                }
            };
            flyout.Items.Add(thumbnails);

            var lockOriginalToTranslationMenuItem = new MenuItem
            {
                Header = Se.Language.Waveform.LockOriginalToTranslation,
                ToggleType = MenuItemToggleType.CheckBox,
                Command = vm.ToggleLockOriginalToTranslationCommand,
            };
            flyout.Items.Add(lockOriginalToTranslationMenuItem);
            vm.MenuItemAudioVisualizerLockOriginalToTranslation = lockOriginalToTranslationMenuItem;

            var showSpeechOnlyMenuItem = new MenuItem
            {
                Name = nameof(Se.Language.Waveform.ShowSpeechOnly),
                Header = Se.Language.Waveform.ShowSpeechOnly,
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = settings.ShowSpeechOnly,
            };
            showSpeechOnlyMenuItem.Click += async (_, _) =>
            {
                // The view model may refuse (runtime or model download declined), so the check
                // mark follows the setting rather than the click.
                await vm.SetWaveformSpeechOnlyAsync(showSpeechOnlyMenuItem.IsChecked);
                showSpeechOnlyMenuItem.IsChecked = settings.ShowSpeechOnly;
            };
            flyout.Items.Add(showSpeechOnlyMenuItem);
            vm.MenuItemAudioVisualizerShowSpeechOnly = showSpeechOnlyMenuItem;

            var separatorDisplayMode = new Separator();
            separatorDisplayMode.DataContext = vm;
            separatorDisplayMode.Bind(Separator.IsVisibleProperty, new Binding(nameof(vm.ShowWaveformDisplayModeSeparator)));
            flyout.Items.Add(separatorDisplayMode);

            var showOnlyWaveformMenuItem = new MenuItem
            {
                Header = Se.Language.Waveform.ShowOnlyWaveform,
                Command = vm.WaveformShowOnlyWaveformCommand,
            }.BindIsVisible(vm, nameof(vm.ShowWaveformOnlyWaveform));
            flyout.Items.Add(showOnlyWaveformMenuItem);

            var showOnlySpectrogramMenuItem = new MenuItem
            {
                Header = Se.Language.Waveform.ShowOnlySpectrogram,
                Command = vm.WaveformShowOnlySpectrogramCommand,
            }.BindIsVisible(vm, nameof(vm.ShowWaveformOnlySpectrogram));
            flyout.Items.Add(showOnlySpectrogramMenuItem);

            var showWaveformAndSpectrogramMenuItem = new MenuItem
            {
                Header = Se.Language.Waveform.ShowWaveformAndSpectrogram,
                Command = vm.WaveformShowWaveformAndSpectrogramCommand,
            }.BindIsVisible(vm, nameof(vm.ShowWaveformWaveformAndSpectrogram));
            flyout.Items.Add(showWaveformAndSpectrogramMenuItem);

            // The flyout is reused across openings, so its menu items can keep keyboard focus
            // after it closes while being detached from the visual tree - which leaves every
            // shortcut dead until the user clicks something (#11744). Hooked here rather than
            // on the control's initial flyout, which this replaces on every layout rebuild.
            flyout.Closed += (_, _) =>
            {
                vm.RestoreFocusIfLost();
                vm.OnWaveformMenuClosed();
            };

            // With the video player undocked (and topmost), the docked waveform's context
            // menu could still be covered by it (#13325).
            WindowService.SuspendUndockedTopmostWhileOpen(flyout);

            vm.AudioVisualizer.MenuFlyout = flyout;
            FrequentMenuCommands.Watch(vm, flyout, "Waveform");
        }

        if (showSubtitleRows || settings.TimelineShowThumbnails)
        {
            var tracks = new TimelineTracks(showSubtitleRows)
            {
                Source = vm.AudioVisualizer,
                GetVideoFileName = () => vm.CurrentVideoFileName,
                GetAllParagraphs = () => vm.Subtitles,
                GetTrackRevision = () => vm.TimelineTrackRevision,
                GetDefinedStyleNames = vm.GetDefinedAssaStyleNamesForTimeline,
                GetPinnedTrackKeys = vm.GetPinnedTimelineTrackKeys,
                IsEditingOriginal = () => vm.IsEditOriginalMode,
                KeepEmptyLane = (group, key) => vm.PinTimelineTrackKey(group, key),
                GetNormalizeEmptyStyleToDefault = () => vm.IsFormatAssaOrSsa,
                GetHasOriginal = () => vm.ShowColumnOriginalText,
                GetCanEditOriginalTimeCodes = () => vm.CanEditOriginalTimeCodes && !vm.IsOriginalLockedToTranslation,
                HasOriginalLine = vm.HasOriginalLine,
                GetReadOnlyOriginalTimeCodes = vm.GetReadOnlyOriginalTimeCodes,
                SetOriginalTimeCodes = vm.SetRowOriginalTimeCodes,
                SelectParagraph = vm.SelectAndScrollToSubtitle,
                TextLabel = Se.Language.General.Text,
                OriginalLabel = Se.Language.General.OriginalText,
                LayerLabel = Se.Language.General.Layer,
                NoneLabel = Se.Language.General.None,
                Grouping = Enum.TryParse<TimelineTrackGrouping>(settings.TimelineTrackGrouping, out var grouping) ? grouping : TimelineTrackGrouping.None,
                ShowVideoRow = settings.TimelineShowThumbnails,
            };
            timelineTracks = tracks;
            GrowContainingRowWithTracks(vm, mainGrid, tracks);

            var timelineGrid = new Grid
            {
                // The floor keeps a tall stack of rows from squeezing the waveform away to nothing.
                RowDefinitions =
                {
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(GridLength.Star) { MinHeight = 40 },
                },
            };
            Grid.SetRow(tracks, 0);
            timelineGrid.Children.Add(tracks);
            tracks.EditText = (cue, bounds) => TimelineTextBox.Open(timelineGrid, vm, cue, bounds);
            Grid.SetRow(vm.AudioVisualizer, 1);
            timelineGrid.Children.Add(vm.AudioVisualizer);


            Grid.SetRow(timelineGrid, 0);
            mainGrid.Children.Add(timelineGrid);
        }
        else
        {
            Grid.SetRow(vm.AudioVisualizer, 0);
            mainGrid.Children.Add(vm.AudioVisualizer);
        }

        // Footer
        // A WrapPanel so a toolbar wider than the waveform pane continues on a second row instead
        // of being clipped at both ends (#15034).
        var controlsPanel = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            ItemsAlignment = WrapPanelItemsAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        controlsPanel.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsWaveformToolbarVisible)));

        var settingPlay = GetToolbarSettingFor(SeWaveformToolbarItemType.Play);
        var buttonPlay = new NonSpaceButton
        {
            Margin = new Thickness(settingPlay.LeftMargin, 0, settingPlay.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingPlay.FontSize),
            Command = vm.TogglePlayPauseCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.PlayPauseHint, shortcuts, nameof(vm.TogglePlayPauseCommand)),
        };
        Attached.SetIcon(buttonPlay, IconNames.Play);
        vm.ButtonWaveformPlay = buttonPlay;

        var settingPlaySelection = GetToolbarSettingFor(SeWaveformToolbarItemType.PlaySelection);
        var buttonPlaySelectedLines = new NonSpaceButton
        {
            Margin = new Thickness(settingPlaySelection.LeftMargin, 0, settingPlaySelection.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingPlaySelection.FontSize),
            Command = vm.PlaySelectedLinesWithoutLoopCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.PlaySelectionHint, shortcuts, nameof(vm.PlaySelectedLinesWithoutLoopCommand)),
        };
        Attached.SetIcon(buttonPlaySelectedLines, IconNames.PlayPlaylist);

        var settingSelectionRepeat = GetToolbarSettingFor(SeWaveformToolbarItemType.Repeat);
        var buttonPlaySelectedLinesRepeat = new NonSpaceButton
        {
            Margin = new Thickness(settingSelectionRepeat.LeftMargin, 0, settingSelectionRepeat.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingSelectionRepeat.FontSize),
            DataContext = vm,
            VerticalAlignment = VerticalAlignment.Center,
            Command = vm.PlaySelectedLinesWithLoopCommand,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.PlaySelectedRepeatHint, shortcuts, nameof(vm.PlaySelectedLinesWithLoopCommand)),
        };
        Attached.SetIcon(buttonPlaySelectedLinesRepeat, IconNames.Refresh);

        var settingPlayNext = GetToolbarSettingFor(SeWaveformToolbarItemType.PlayNext);
        var buttonPlayNext = new NonSpaceButton
        {
            Margin = new Thickness(settingPlayNext.LeftMargin, 0, settingPlayNext.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingPlayNext.FontSize),
            Command = vm.PlayNextCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.PlayNextHint, shortcuts, nameof(vm.PlayNextCommand)),
        };
        Attached.SetIcon(buttonPlayNext, IconNames.SkipNext);

        // SE 4 "Translate tab" style text buttons: play a single line and stop at its end
        // (unlike the icon PlayNext button, which keeps playing past the line).
        var settingTextPrevious = GetToolbarSettingFor(SeWaveformToolbarItemType.TextPrevious);
        var buttonTextPrevious = new NonSpaceButton
        {
            Content = Se.Language.General.Previous,
            Margin = new Thickness(settingTextPrevious.LeftMargin, 0, settingTextPrevious.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingTextPrevious.FontSize),
            VerticalAlignment = VerticalAlignment.Center,
            Command = vm.PlayPreviousAndStopCommand,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.TextPreviousHint, shortcuts, nameof(vm.PlayPreviousAndStopCommand)),
        };

        var settingTextPlay = GetToolbarSettingFor(SeWaveformToolbarItemType.TextPlay);
        var buttonTextPlay = new NonSpaceButton
        {
            // "Play current" like SE 4's Translate tab - "Play" alone reads as the plain
            // play/pause button next to it, which is a different action.
            Content = Se.Language.General.PlayCurrent,
            Margin = new Thickness(settingTextPlay.LeftMargin, 0, settingTextPlay.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingTextPlay.FontSize),
            VerticalAlignment = VerticalAlignment.Center,
            Command = vm.PlaySelectedLinesWithoutLoopCommand,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.TextPlayHint, shortcuts, nameof(vm.PlaySelectedLinesWithoutLoopCommand)),
        };

        var settingTextPause = GetToolbarSettingFor(SeWaveformToolbarItemType.TextPause);
        var buttonTextPause = new NonSpaceButton
        {
            Content = Se.Language.General.Pause,
            Margin = new Thickness(settingTextPause.LeftMargin, 0, settingTextPause.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingTextPause.FontSize),
            VerticalAlignment = VerticalAlignment.Center,
            Command = vm.PauseCommand,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.TextPauseHint, shortcuts, nameof(vm.PauseCommand)),
        };

        var settingTextNext = GetToolbarSettingFor(SeWaveformToolbarItemType.TextNext);
        var buttonTextNext = new NonSpaceButton
        {
            Content = Se.Language.General.Next,
            Margin = new Thickness(settingTextNext.LeftMargin, 0, settingTextNext.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingTextNext.FontSize),
            VerticalAlignment = VerticalAlignment.Center,
            Command = vm.PlayNextAndStopCommand,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.TextNextHint, shortcuts, nameof(vm.PlayNextAndStopCommand)),
        };

        // SE 4 parity: the Previous/Play/Next buttons put focus in the subtitle text box so the
        // user can start typing right away (translate workflow). FocusTextBox posts the focus to
        // the dispatcher, so it lands after the play command has run.
        buttonTextPrevious.Click += (_, _) => vm.FocusTextBoxCommand.Execute(null);
        buttonTextPlay.Click += (_, _) => vm.FocusTextBoxCommand.Execute(null);
        buttonTextNext.Click += (_, _) => vm.FocusTextBoxCommand.Execute(null);

        var settingPlayNew = GetToolbarSettingFor(SeWaveformToolbarItemType.New);
        var buttonNew = new NonSpaceButton
        {
            Margin = new Thickness(settingPlayNew.LeftMargin, 0, settingPlayNew.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingPlayNew.FontSize),
            Command = vm.WaveformInsertAtPositionAndFocusTextBoxCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.NewHint, shortcuts, nameof(vm.WaveformInsertAtPositionAndFocusTextBoxCommand)),
        };
        Attached.SetIcon(buttonNew, IconNames.Plus);

        var settingOffsetTheRest = GetToolbarSettingFor(SeWaveformToolbarItemType.SetStartAndOffsetTheRest);
        var buttonSetStartAndOffsetTheRest = new NonSpaceButton
        {
            Margin = new Thickness(settingOffsetTheRest.LeftMargin, 0, settingOffsetTheRest.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingOffsetTheRest.FontSize),
            Command = vm.WaveformSetStartAndOffsetTheRestCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SetStartAndOffsetTheRestHint, shortcuts, nameof(vm.WaveformSetStartAndOffsetTheRestCommand)),
        };
        Attached.SetIcon(buttonSetStartAndOffsetTheRest, IconNames.ArrowExpandRight);

        // "Move lines X ms" groups (#14789): back buttons, a scope icon, then forward buttons. The
        // custom slots are changed in the Shortcuts window, which doesn't rebuild the layout, so
        // the view model re-runs these refreshers to update milliseconds and shortcut keys.
        var moveLinesRefreshers = new List<Action<List<ShortCut>>>();
        var panelMoveSelectedLines = MakeMoveLinesPanel(vm, MoveLinesScope.Selected,
            GetToolbarSettingFor(SeWaveformToolbarItemType.MoveSelectedLines), IconNames.FormatListChecks, moveLinesRefreshers);
        var panelMoveSelectedLinesAndFollowing = MakeMoveLinesPanel(vm, MoveLinesScope.SelectedAndForward,
            GetToolbarSettingFor(SeWaveformToolbarItemType.MoveSelectedLinesAndFollowing), IconNames.ArrowExpandRight, moveLinesRefreshers);
        var panelMoveAllLines = MakeMoveLinesPanel(vm, MoveLinesScope.All,
            GetToolbarSettingFor(SeWaveformToolbarItemType.MoveAllLines), IconNames.SelectAll, moveLinesRefreshers);
        foreach (var refresher in moveLinesRefreshers)
        {
            refresher(shortcuts);
        }

        vm.RefreshWaveformMoveLinesButtons = moveLinesRefreshers.Count == 0
            ? null
            : () =>
            {
                var usedShortcuts = ShortcutsMain.GetUsedShortcuts(vm);
                foreach (var moveLinesRefresher in moveLinesRefreshers)
                {
                    moveLinesRefresher(usedShortcuts);
                }
            };

        var settingSetStart = GetToolbarSettingFor(SeWaveformToolbarItemType.SetStart);
        var buttonSetStart = new NonSpaceButton
        {
            Margin = new Thickness(settingSetStart.LeftMargin, 0, settingSetStart.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingSetStart.FontSize),
            Command = vm.WaveformSetStartCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SetStartHint, shortcuts, nameof(vm.WaveformSetStartCommand)),
        };
        Attached.SetIcon(buttonSetStart, IconNames.RayStart);

        var settingSetEnd = GetToolbarSettingFor(SeWaveformToolbarItemType.SetEnd);
        var buttonSetEnd = new NonSpaceButton
        {
            Margin = new Thickness(settingSetEnd.LeftMargin, 0, settingSetEnd.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingSetEnd.FontSize),
            Command = vm.WaveformSetEndCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SetEndHint, shortcuts, nameof(vm.WaveformSetEndCommand)),
        };
        //buttonSetEnd.KeyUp += vm.KeyDownIgnoreAfterShortcuts;
        Attached.SetIcon(buttonSetEnd, IconNames.RayEnd);

        // SE 4 "Adjust tab" buttons (#15034). The shared General strings have no "{0}" shortcut
        // slot like the waveform hints, so one is appended for the tooltip.
        var settingSetEndAndGoToNext = GetToolbarSettingFor(SeWaveformToolbarItemType.SetEndAndGoToNext);
        var buttonSetEndAndGoToNext = new NonSpaceButton
        {
            Margin = new Thickness(settingSetEndAndGoToNext.LeftMargin, 0, settingSetEndAndGoToNext.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingSetEndAndGoToNext.FontSize),
            Command = vm.WaveformSetEndAndGoToNextCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(Se.Language.General.SetEndAndGoToNext + " {0}", shortcuts, nameof(vm.WaveformSetEndAndGoToNextCommand)),
        };
        Attached.SetIcon(buttonSetEndAndGoToNext, IconNames.RayEndArrow);

        var settingPlayFromJustBeforeText = GetToolbarSettingFor(SeWaveformToolbarItemType.PlayFromJustBeforeText);
        var buttonPlayFromJustBeforeText = new NonSpaceButton
        {
            Margin = new Thickness(settingPlayFromJustBeforeText.LeftMargin, 0, settingPlayFromJustBeforeText.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingPlayFromJustBeforeText.FontSize),
            Command = vm.VideoPlayFromJustBeforeTextCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(Se.Language.General.PlayFromJustBeforeText + " {0}", shortcuts, nameof(vm.VideoPlayFromJustBeforeTextCommand)),
        };
        Attached.SetIcon(buttonPlayFromJustBeforeText, IconNames.Replay);

        var settingRemoveBlank = GetToolbarSettingFor(SeWaveformToolbarItemType.RemoveBlankLines);
        var buttonRemoveBlankLines = new NonSpaceButton
        {
            Margin = new Thickness(settingRemoveBlank.LeftMargin, 0, settingRemoveBlank.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingRemoveBlank.FontSize),
            Command = vm.RemoveBlankLinesCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.RemoveBlankLines, shortcuts, nameof(vm.RemoveBlankLinesCommand)),
        };
        Attached.SetIcon(buttonRemoveBlankLines, IconNames.CardRemoveOutline);

        var settingHorizontalZoom = GetToolbarSettingFor(SeWaveformToolbarItemType.HorizontalZoom);
        var iconHorizontal = new Icon
        {
            Value = IconNames.ArrowLeftRightBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
            FontSize = settingHorizontalZoom.FontSize,
        };
        var sliderHorizontalZoom = new Slider
        {
            Minimum = 0.1,
            Maximum = 5.0,
            Width = 80,
            VerticalAlignment = VerticalAlignment.Center,
            Value = 1,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.ZoomHorizontalHint, shortcuts),
            // Accessible name for screen readers (the slider only has a visual icon/tooltip otherwise).
            [AutomationProperties.NameProperty] = string.Format(languageHints.ZoomHorizontalHint, string.Empty).TrimEnd(),
        };
        sliderHorizontalZoom.TemplateApplied += (s, e) =>
        {
            if (e.NameScope.Find<Thumb>("thumb") is Thumb thumb)
            {
                thumb.Width = 14;
                thumb.Height = 14;
            }
        };
        sliderHorizontalZoom.Bind(RangeBase.ValueProperty, new Binding(nameof(vm.AudioVisualizer) + "." + nameof(vm.AudioVisualizer.ZoomFactor)));

        var labelHorizontalZoom = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            FontSize = UiUtil.ScaledFontSize(settingHorizontalZoom.FontSize),
            [UiUtil.DesignFontSizeProperty] = settingHorizontalZoom.FontSize,
            Margin = new Thickness(0, -15, 0, 0),
        };
        labelHorizontalZoom.Bind(TextBlock.TextProperty, new Binding(nameof(vm.AudioVisualizer) + "." + nameof(vm.AudioVisualizer.ZoomFactor))
        {
            StringFormat = "{0:0}%",
            Converter = new Avalonia.Data.Converters.FuncValueConverter<double, int>(v => (int)(v * 100)),
        });

        var panelHorizontalZoom = MakeZoomPanel(settingHorizontalZoom, iconHorizontal, sliderHorizontalZoom, labelHorizontalZoom);

        var settingVerticalZoom = GetToolbarSettingFor(SeWaveformToolbarItemType.VerticalZoom);
        var iconVertical = new Icon
        {
            Value = IconNames.ArrowUpDownBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
            FontSize = settingVerticalZoom.FontSize,
        };
        var sliderVerticalZoom = new Slider
        {
            Minimum = 0.1,
            Maximum = 5.0,
            Width = 80,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 0),
            Value = 1,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.ZoomVerticalHint, shortcuts),
            [AutomationProperties.NameProperty] = string.Format(languageHints.ZoomVerticalHint, string.Empty).TrimEnd(),
        };
        sliderVerticalZoom.TemplateApplied += (s, e) =>
        {
            if (e.NameScope.Find<Thumb>("thumb") is Thumb thumb)
            {
                thumb.Width = 14;
                thumb.Height = 14;
            }
        };
        sliderVerticalZoom.Bind(RangeBase.ValueProperty, new Binding(nameof(vm.AudioVisualizer) + "." + nameof(vm.AudioVisualizer.VerticalZoomFactor)));

        var labelVerticalZoom = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            FontSize = UiUtil.ScaledFontSize(settingVerticalZoom.FontSize),
            [UiUtil.DesignFontSizeProperty] = settingVerticalZoom.FontSize,
            Margin = new Thickness(0, -15, 0, 0),
        };
        labelVerticalZoom.Bind(TextBlock.TextProperty, new Binding(nameof(vm.AudioVisualizer) + "." + nameof(vm.AudioVisualizer.VerticalZoomFactor))
        {
            StringFormat = "{0:0}%",
            Converter = new Avalonia.Data.Converters.FuncValueConverter<double, int>(v => (int)(v * 100)),
        });

        var panelVerticalZoom = MakeZoomPanel(settingVerticalZoom, iconVertical, sliderVerticalZoom, labelVerticalZoom);

        var settingPosition = GetToolbarSettingFor(SeWaveformToolbarItemType.VideoPositionSlider);
        var sliderPosition = new Slider
        {
            Minimum = 0,
            Width = 160,
            Value = 0,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(settingPosition.LeftMargin, 0, settingPosition.RightMargin, 0),
            Focusable = true,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.VideoPosition, shortcuts),
            [AutomationProperties.NameProperty] = Se.Language.General.VideoPosition,
        };
        sliderPosition.TemplateApplied += (s, e) =>
        {
            if (e.NameScope.Find<Thumb>("thumb") is Thumb thumb)
            {
                thumb.Width = 14;
                thumb.Height = 14;
            }
        };

        if (vm.VideoPlayerControl != null)
        {
            sliderPosition.Bind(RangeBase.MaximumProperty, new Binding(nameof(vm.VideoPlayerControl) + "." + nameof(vm.VideoPlayerControl.Duration)));
            sliderPosition.Bind(RangeBase.ValueProperty, new Binding(nameof(vm.VideoPlayerControl) + "." + nameof(vm.VideoPlayerControl.Position)));
        }
        else
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(2000);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    var vp = vm.GetVideoPlayerControl(); // videoPlayerUndockedViewModel.VideoPlayerControl;
                    sliderPosition.DataContext = vp;
                    sliderPosition.Bind(RangeBase.MaximumProperty, new Binding(nameof(vp.Duration)));
                    sliderPosition.Bind(RangeBase.ValueProperty, new Binding(nameof(vp.Position)));
                });
            });
        }

        // This slider is TwoWay-bound to VideoPlayerControl.Position, so it must also flip
        // the control's own user-moving gate: without that, the control's position timer
        // keeps writing mpv's position into Position mid-drag and the binding yanks the
        // thumb back and forth between the mouse and the not-yet-seeked position - the
        // #13910 jitter, which fixing only the control's built-in slider left behind here.
        var sliderPositionUserMoving = false;
        var setSliderPositionUserMoving = (bool moving) =>
        {
            sliderPositionUserMoving = moving;
            vm.GetVideoPlayerControl()?.SetUserMovingPositionSlider(moving);
        };
        sliderPosition.AddHandler(InputElement.PointerPressedEvent, (_, _) => setSliderPositionUserMoving(true), RoutingStrategies.Tunnel);
        sliderPosition.AddHandler(InputElement.PointerReleasedEvent, (_, _) => setSliderPositionUserMoving(false), RoutingStrategies.Tunnel);
        sliderPosition.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) => setSliderPositionUserMoving(false), RoutingStrategies.Tunnel);
        sliderPosition.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown)
            {
                setSliderPositionUserMoving(true);
            }
        }, RoutingStrategies.Tunnel);
        sliderPosition.AddHandler(InputElement.KeyUpEvent, (_, _) => setSliderPositionUserMoving(false), RoutingStrategies.Tunnel);
        sliderPosition.ValueChanged += (_, e) =>
        {
            if (!sliderPositionUserMoving)
            {
                return;
            }

            var av = vm.AudioVisualizer;
            if (av?.WavePeaks == null || av.Bounds.Width <= 0 || av.ZoomFactor <= 0 || av.WavePeaks.SampleRate <= 0)
            {
                return;
            }

            var halfWidthInSeconds = (av.Bounds.Width / 2) / (av.WavePeaks.SampleRate * av.ZoomFactor);
            av.StartPositionSeconds = e.NewValue - halfWidthInSeconds;
        };

        // SE 4's editable video position box (#12266). The slider above is for scrubbing; this is
        // the exact-time counterpart - type a time code to jump there, step it by one millisecond
        // (or frame) with the spinner/Up-Down/wheel, and copy the current position out with Ctrl+C.
        var settingPositionText = GetToolbarSettingFor(SeWaveformToolbarItemType.VideoPositionText);
        var timeCodePosition = new TimeCodeUpDown
        {
            UseVideoOffset = true,
            GetExactFrameGrid = () => vm.ExactFrameGrid,
            PreciseFramePosition = true,
            IsCompact = true,
            Height = Math.Max(26, UiUtil.ScaledFontSize(settingPositionText.FontSize) * 1.5 + 6),
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = UiUtil.ScaledFontSize(settingPositionText.FontSize),
            Margin = new Thickness(settingPositionText.LeftMargin, 0, settingPositionText.RightMargin, 0),
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.VideoPositionTextBox, shortcuts),
            [AutomationProperties.NameProperty] = Se.Language.General.VideoPosition,
        };

        // Guards for the two-way loop below: "updating" is set while the refresh timer writes the
        // player's position into the box, so its ValueChanged is not mistaken for a user edit.
        var positionGrid = vm.ExactFrameGrid;
        var positionTextUpdating = false;
        var positionTextEditedTicks = 0L;

        // The box holds still while it is being edited, so the refresh below can't overwrite what
        // was typed and yank the caret. A running video moves on its own, so then the box keeps
        // following even while focused (same rule as the point-sync dialog) - except for a moment
        // after an actual edit, which covers stepping with the spinner buttons or the wheel, where
        // focus never moves into the box at all.
        bool IsEditingPositionText() =>
            (timeCodePosition.IsKeyboardFocusWithin && vm.GetVideoPlayerControl()?.IsPlaying != true) ||
            Environment.TickCount64 - positionTextEditedTicks < 500;

        var positionTextTimer = new UiTickPump(TimeSpan.FromMilliseconds(100)); // posted ticks, not a DispatcherTimer - see UiTickPump
        positionTextTimer.Tick += (_, _) =>
        {
            var vp = vm.GetVideoPlayerControl();
            if (vp == null || IsEditingPositionText())
            {
                return;
            }

            positionTextUpdating = true;
            if (positionGrid != vm.ExactFrameGrid)
            {
                positionGrid = vm.ExactFrameGrid;
                timeCodePosition.RefreshDisplayFormat();
            }

            timeCodePosition.Value = TimeSpan.FromSeconds(Math.Max(0, vp.Position));
            positionTextUpdating = false;
        };

        // The item is hidden by default, so only pay for the timer once it is actually on the
        // toolbar - and stop it again when a layout rebuild throws this control away.
        timeCodePosition.AttachedToVisualTree += (_, _) => positionTextTimer.Start();
        timeCodePosition.DetachedFromVisualTree += (_, _) => positionTextTimer.Stop();

        timeCodePosition.ValueChanged += (_, value) =>
        {
            if (positionTextUpdating)
            {
                return;
            }

            positionTextEditedTicks = Environment.TickCount64;

            var vp = vm.GetVideoPlayerControl();
            if (vp == null)
            {
                return;
            }

            var seconds = Math.Max(0, value.TotalSeconds);
            if (vp.Duration > 0 && seconds > vp.Duration)
            {
                seconds = vp.Duration;
            }

            // Flip the control's user-moving gate around the write so this counts as a user seek:
            // that pins the waveform playhead to the target and centers on it, instead of letting
            // the cursor lag behind on the not-yet-seeked position (see OnVideoPlayerUserSeeked).
            vp.SetUserMovingPositionSlider(true);
            try
            {
                vp.Position = seconds;
            }
            finally
            {
                vp.SetUserMovingPositionSlider(false);
            }
        };

        var settingSpeed = GetToolbarSettingFor(SeWaveformToolbarItemType.PlaybackSpeed);
        var labelSpeed = UiUtil.MakeLabel(Se.Language.General.Speed);
        labelSpeed.FontSize = UiUtil.ScaledFontSize(settingSpeed.FontSize);
        labelSpeed.SetValue(UiUtil.DesignFontSizeProperty, (double)settingSpeed.FontSize);
        var comboBoxSpeed = new ComboBox
        {
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = UiUtil.ScaledFontSize(settingSpeed.FontSize),
            [UiUtil.DesignFontSizeProperty] = settingSpeed.FontSize,
            MinHeight = 22,
            Padding = new Thickness(6, 2, 0, 2),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            // The adjacent "Speed" TextBlock is not auto-associated, so name the combo box explicitly.
            [AutomationProperties.NameProperty] = Se.Language.General.PlaybackSpeed,
        };
        comboBoxSpeed.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(vm.Speeds)));
        comboBoxSpeed.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(vm.SelectedSpeed)) { Mode = BindingMode.TwoWay });
        comboBoxSpeed.SelectionChanged += (s, e) =>
        {
            if (vm.AudioVisualizer != null && comboBoxSpeed.SelectedItem is string s1 && s1.EndsWith("x") &&
                double.TryParse(s1.Trim('x'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double speed))
            {
                vm.GetVideoPlayerControl()?.SetSpeed(speed);
            }
        };
        var panelSpeed = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(settingSpeed.LeftMargin, 0, settingSpeed.RightMargin, 0),
            Children =
            {
                labelSpeed,
                comboBoxSpeed
            }
        };

        // Audio-track picker: choose which audio track the waveform is extracted from. Only rendered
        // when the open video has more than one audio track (IsAudioTracksVisible), on top of the
        // toolbar item's own configured visibility. Each item's label includes a rough
        // extraction-time estimate, so a heavy lossless track (e.g. TrueHD ~5 min) vs. a light one
        // (e.g. AC3 ~25 sec) is obvious before choosing.
        var settingAudioTrack = GetToolbarSettingFor(SeWaveformToolbarItemType.AudioTrackPicker);
        var audioTracksLabel = Se.Language.Main.Menu.AudioTracks.Replace("_", string.Empty);
        var iconAudioTrack = new Icon
        {
            Value = IconNames.Waveform,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
            FontSize = settingAudioTrack.FontSize + 6,
        };
        var comboBoxAudioTrack = new ComboBox
        {
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = UiUtil.ScaledFontSize(settingAudioTrack.FontSize),
            MinHeight = 22,
            MinWidth = 0,
            Padding = new Thickness(4, 2, 0, 2),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            [ToolTip.TipProperty] = audioTracksLabel,
            [AutomationProperties.NameProperty] = audioTracksLabel,
        };
        comboBoxAudioTrack.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(vm.WaveformAudioTracks)));
        comboBoxAudioTrack.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(vm.SelectedWaveformAudioTrack)) { Mode = BindingMode.TwoWay });

        var panelAudioTrack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(settingAudioTrack.LeftMargin, 0, settingAudioTrack.RightMargin, 0),
            DataContext = vm,
            Children = { iconAudioTrack, comboBoxAudioTrack },
        };
        panelAudioTrack.Bind(StackPanel.IsVisibleProperty, new Binding(nameof(vm.IsAudioTracksVisible)));

        var settingAutoSelectOnPlay = GetToolbarSettingFor(SeWaveformToolbarItemType.AutoSelectOnPlay);
        var toggleButtonAutoSelectOnPlay = new ToggleButton
        {
            DataContext = vm,
            [!ToggleButton.IsCheckedProperty] = new Binding(nameof(vm.SelectCurrentSubtitleWhilePlaying)) { Mode = BindingMode.TwoWay },
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = UiUtil.ScaledFontSize(settingAutoSelectOnPlay.FontSize),
            Margin = new Thickness(settingAutoSelectOnPlay.LeftMargin, 0, settingAutoSelectOnPlay.RightMargin, 0),
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SelectCurrentLineWhilePlayingHint, shortcuts),
        };
        Attached.SetIcon(toggleButtonAutoSelectOnPlay, IconNames.AnimationPlay);
        toggleButtonAutoSelectOnPlay.IsCheckedChanged += (s, e) => vm.AutoSelectOnPlayCheckedChanged();

        // The A/B switch (#16354): which subtitle's timing the waveform edits. Only shown with an
        // original open, like the audio-track picker only shows for a multi-track video.
        var settingEditOriginal = GetToolbarSettingFor(SeWaveformToolbarItemType.EditOriginalTiming);
        var toggleButtonEditOriginal = new ToggleButton
        {
            DataContext = vm,
            [!ToggleButton.IsCheckedProperty] = new Binding(nameof(vm.IsWaveformEditingOriginal)) { Mode = BindingMode.TwoWay },
            [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnOriginalText)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(settingEditOriginal.LeftMargin, 0, settingEditOriginal.RightMargin, 0),
            FontSize = UiUtil.ScaledFontSize(settingEditOriginal.FontSize),
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(Se.Language.Waveform.EditOriginalTiming, shortcuts, nameof(vm.ToggleWaveformEditOriginalCommand)),
        };
        Attached.SetIcon(toggleButtonEditOriginal, IconNames.SwapVertical);
        AutomationProperties.SetName(toggleButtonEditOriginal, Se.Language.Waveform.EditOriginalTiming);

        var settingCenter = GetToolbarSettingFor(SeWaveformToolbarItemType.Center);
        var toggleButtonCenter = new ToggleButton
        {
            DataContext = vm,
            [!ToggleButton.IsCheckedProperty] = new Binding(nameof(vm.WaveformCenter)) { Mode = BindingMode.TwoWay },
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = UiUtil.ScaledFontSize(settingCenter.FontSize),
            Margin = new Thickness(settingCenter.LeftMargin, 0, settingCenter.RightMargin, 0),
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.CenterWaveformHint, shortcuts),
        };
        Attached.SetIcon(toggleButtonCenter, IconNames.AlignHorizontalCenter);
        toggleButtonCenter.IsCheckedChanged += (s, e) => vm.WaveformCenterCheckedChanged();

        var settingVideoSeek = GetToolbarSettingFor(SeWaveformToolbarItemType.VideoSeek);
        var buttonSeekBack = new NonSpaceButton
        {
            FontSize = UiUtil.ScaledFontSize(settingVideoSeek.FontSize),
            VerticalAlignment = VerticalAlignment.Center,
            Command = vm.WaveformVideoSeekBackCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SeekBackHint, shortcuts, nameof(vm.WaveformVideoSeekBackCommand)),
        };
        Attached.SetIcon(buttonSeekBack, IconNames.ChevronDoubleLeft);
        AutomationProperties.SetName(buttonSeekBack, string.Format(languageHints.SeekBackHint, string.Empty).TrimEnd());

        var comboBoxSeekSeconds = new ComboBox
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            FontSize = UiUtil.ScaledFontSize(settingVideoSeek.FontSize),
            [UiUtil.DesignFontSizeProperty] = settingVideoSeek.FontSize,
            MinHeight = 22,
            // The Fluent ComboBox theme forces MinWidth ~64; clear it so the box shrinks to the
            // widest item ("0.25") instead of leaving a wide gap before the drop-down arrow.
            MinWidth = 0,
            Padding = new Thickness(4, 2, 0, 2),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SeekAmountHint, shortcuts),
            [AutomationProperties.NameProperty] = string.Format(languageHints.SeekAmountHint, string.Empty).TrimEnd(),
        };
        comboBoxSeekSeconds.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(vm.VideoSeekAmounts)));
        comboBoxSeekSeconds.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(vm.SelectedVideoSeekAmount)) { Mode = BindingMode.TwoWay });

        var buttonSeekForward = new NonSpaceButton
        {
            FontSize = UiUtil.ScaledFontSize(settingVideoSeek.FontSize),
            VerticalAlignment = VerticalAlignment.Center,
            Command = vm.WaveformVideoSeekForwardCommand,
            FontWeight = FontWeight.Bold,
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SeekForwardHint, shortcuts, nameof(vm.WaveformVideoSeekForwardCommand)),
        };
        Attached.SetIcon(buttonSeekForward, IconNames.ChevronDoubleRight);
        AutomationProperties.SetName(buttonSeekForward, string.Format(languageHints.SeekForwardHint, string.Empty).TrimEnd());

        var panelVideoSeek = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(settingVideoSeek.LeftMargin, 0, settingVideoSeek.RightMargin, 0),
            Children =
            {
                buttonSeekBack,
                comboBoxSeekSeconds,
                buttonSeekForward,
            },
        };

        // SE 4's retained text box (#14541): the selected line's text as it was on selection, so a
        // machine translation stays readable while it is typed over. A read-only TextBox rather
        // than a TextBlock so the text can be selected and copied (#15035).
        var settingInitialText = GetToolbarSettingFor(SeWaveformToolbarItemType.InitialText);
        var textBoxInitialText = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = false,
            Width = settingInitialText.GetWidthOrDefault(),
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = UiUtil.ScaledFontSize(settingInitialText.FontSize),
            Margin = new Thickness(settingInitialText.LeftMargin, 0, settingInitialText.RightMargin, 0),
            [!TextBox.TextProperty] = new Binding(nameof(vm.InitialLineText)) { Source = vm, Mode = BindingMode.OneWay },
            [!Visual.EffectProperty] = new Binding(nameof(vm.SubtitleTextEffect)) { Source = vm, Mode = BindingMode.OneWay },
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.InitialTextHint, shortcuts),
            [AutomationProperties.NameProperty] = languageHints.InitialText,
        };

        // Rule-profile picker (#16236): the profiles from Settings > Rules in a slim drop-down
        // behind an icon, like the audio-track picker, so the active profile can be switched
        // without opening a dialog. Long names are trimmed in the closed box (the drop-down shows
        // them in full); the tooltip names the active profile.
        var settingRuleProfile = GetToolbarSettingFor(SeWaveformToolbarItemType.RuleProfile);
        var ruleProfileLabel = string.Format(languageHints.RuleProfileHint, string.Empty).TrimEnd();
        var iconRuleProfile = new Icon
        {
            Value = IconNames.Tune,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 2, 0),
            FontSize = settingRuleProfile.FontSize + 6,
        };
        var comboBoxRuleProfile = new ComboBox
        {
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = UiUtil.ScaledFontSize(settingRuleProfile.FontSize),
            MinHeight = 22,
            MinWidth = 0,
            MaxWidth = 180,
            Padding = new Thickness(4, 2, 0, 2),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            [AutomationProperties.NameProperty] = ruleProfileLabel,
            // Bound, not assigned: the template's TextBlock is recycled for the closed box, so an
            // assigned Text would keep showing the first profile after a switch.
            ItemTemplate = new FuncDataTemplate<string>((_, _) => new TextBlock
            {
                [!TextBlock.TextProperty] = new Binding(),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            }, true),
        };
        comboBoxRuleProfile.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(vm.RuleProfiles)));
        comboBoxRuleProfile.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(vm.SelectedRuleProfile)) { Mode = BindingMode.TwoWay });
        var panelRuleProfile = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(settingRuleProfile.LeftMargin, 0, settingRuleProfile.RightMargin, 0),
            DataContext = vm,
            Children = { iconRuleProfile, comboBoxRuleProfile },
        };
        if (Se.Settings.Appearance.ShowHints)
        {
            panelRuleProfile.Bind(ToolTip.TipProperty, new Binding(nameof(vm.SelectedRuleProfile))
            {
                Converter = new Avalonia.Data.Converters.FuncValueConverter<string?, string>(name => string.Format(languageHints.RuleProfileHint, name ?? string.Empty).TrimEnd()),
            });
        }

        var settingMore = GetToolbarSettingFor(SeWaveformToolbarItemType.More);
        var buttonMore = new NonSpaceButton
        {
            FontSize = UiUtil.ScaledFontSize(settingMore.FontSize),
            Margin = new Thickness(settingMore.LeftMargin, 0, settingMore.RightMargin, 0),
            [ToolTip.TipProperty] = UiUtil.MakeToolTip(Se.Language.General.More, shortcuts),
        };
        Attached.SetIcon(buttonMore, "fa-ellipsis-v");

        var flyoutMore = new MenuFlyout();
        buttonMore.Flyout = flyoutMore;
        buttonMore.Click += (s, e) => flyoutMore.ShowAt(buttonMore, true);
        // With the video player undocked (and topmost), it could cover this menu (#13493).
        WindowService.SuspendUndockedTopmostWhileOpen(flyoutMore);
        var menuItemResetZoom = new MenuItem
        {
            Header = string.Format(languageHints.ResetZoomAndSpeed, UiUtil.MakeShortcutsString(shortcuts, nameof(vm.ResetWaveformZoomAndSpeedCommand))),
            Command = vm.ResetWaveformZoomAndSpeedCommand,
        };
        flyoutMore.Items.Add(menuItemResetZoom);
        var menuItemConfigureToolbar = new MenuItem
        {
            Header = languageHints.ConfigureToolbarItems,
            Command = vm.ConfigureWaveformToolbarItemsCommand,
        };
        flyoutMore.Items.Add(menuItemConfigureToolbar);

        // Keep "Hide toolbar" last - it's the destructive/exit action of this menu.
        var menuItemHideControls = new MenuItem
        {
            Header = string.Format(languageHints.HideWaveformToolbar, string.Empty),
            Command = vm.HideWaveformToolbarCommand,
        };
        flyoutMore.Items.Add(menuItemHideControls);
        FrequentMenuCommands.Watch(vm, flyoutMore, "WaveformToolbar/More");

        // The waveform toolbar buttons only contain an icon, so their automation peer would
        // otherwise expose the icon control's type name ("Optris...Icon") as the accessible name -
        // useless to a screen reader. Give each one a real name, reusing the localized hint strings
        // (same concise form ToolbarItemDisplay uses). The buttons are already keyboard-focusable.
        void SetAccessibleName(Control control, string hint) =>
            AutomationProperties.SetName(control, string.Format(hint, string.Empty).TrimEnd());

        SetAccessibleName(buttonPlay, languageHints.PlayPauseHint);
        SetAccessibleName(buttonPlaySelectedLines, languageHints.PlaySelectionHint);
        SetAccessibleName(buttonPlaySelectedLinesRepeat, languageHints.PlaySelectedRepeatHint);
        SetAccessibleName(buttonPlayNext, languageHints.PlayNextHint);
        SetAccessibleName(buttonNew, languageHints.NewHint);
        SetAccessibleName(buttonSetStartAndOffsetTheRest, languageHints.SetStartAndOffsetTheRestHint);
        SetAccessibleName(buttonSetStart, languageHints.SetStartHint);
        SetAccessibleName(buttonSetEnd, languageHints.SetEndHint);
        AutomationProperties.SetName(buttonSetEndAndGoToNext, Se.Language.General.SetEndAndGoToNext);
        AutomationProperties.SetName(buttonPlayFromJustBeforeText, Se.Language.General.PlayFromJustBeforeText);
        SetAccessibleName(buttonRemoveBlankLines, languageHints.RemoveBlankLines);
        SetAccessibleName(toggleButtonAutoSelectOnPlay, languageHints.SelectCurrentLineWhilePlayingHint);
        SetAccessibleName(toggleButtonCenter, languageHints.CenterWaveformHint);
        AutomationProperties.SetName(buttonMore, Se.Language.General.More);

        // Row grouping for the editor-style layout: a configurable toolbar item that only
        // exists there, and the same choice in the context menu for when it is switched off.
        Button? buttonTimelineGrouping = null;
        if (showSubtitleRows && timelineTracks != null)
        {
            var groupingItems = new List<(MenuItem Item, TimelineTrackGrouping Grouping)>();
            var settingGrouping = GetToolbarSettingFor(SeWaveformToolbarItemType.TimelineTrackGrouping);
            buttonTimelineGrouping = new NonSpaceButton
            {
                Margin = new Thickness(settingGrouping.LeftMargin, 0, settingGrouping.RightMargin, 0),
                FontSize = UiUtil.ScaledFontSize(settingGrouping.FontSize),
            };
            Attached.SetIcon(buttonTimelineGrouping, IconNames.LayersOutline);
            AutomationProperties.SetName(buttonTimelineGrouping, Se.Language.Waveform.TimelineGroupTracksBy);
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(buttonTimelineGrouping, new TextBlock
                {
                    Text = Se.Language.Waveform.TimelineGroupTracksBy + Environment.NewLine + Se.Language.Waveform.TimelineEditingHint,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 340,
                });
            }

            var flyoutGrouping = new MenuFlyout();
            var addTrackControls = new List<Control>();
            void SyncGroupingChecks(TimelineTrackGrouping selected)
            {
                foreach (var other in groupingItems)
                {
                    other.Item.IsChecked = other.Grouping == selected;
                }
            }

            void UpdateAddTrackVisibility()
            {
                var visible = timelineTracks.Grouping != TimelineTrackGrouping.None || vm.IsFormatAssaOrSsa;
                foreach (var control in addTrackControls)
                {
                    control.IsVisible = visible;
                }
            }

            MenuItem MakeAddTrackMenuItem()
            {
                var addItem = new MenuItem
                {
                    Name = nameof(Se.Language.Waveform.TimelineAddTrack),
                    Header = Se.Language.Waveform.TimelineAddTrack,
                };
                addItem.Click += async (_, _) => await vm.AddTimelineTrackAsync(timelineTracks, SyncGroupingChecks);
                return addItem;
            }

            foreach (var item in MakeTimelineGroupingMenuItems(timelineTracks, groupingItems, SyncGroupingChecks))
            {
                flyoutGrouping.Items.Add(item);
            }

            var flyoutAddTrackSeparator = new Separator();
            var flyoutAddTrackItem = MakeAddTrackMenuItem();
            flyoutGrouping.Items.Add(flyoutAddTrackSeparator);
            flyoutGrouping.Items.Add(flyoutAddTrackItem);
            addTrackControls.Add(flyoutAddTrackSeparator);
            addTrackControls.Add(flyoutAddTrackItem);
            flyoutGrouping.Opening += (_, _) => UpdateAddTrackVisibility();

            buttonTimelineGrouping.Flyout = flyoutGrouping;
            FrequentMenuCommands.Watch(vm, flyoutGrouping, "WaveformToolbar/Grouping");
            WindowService.SuspendUndockedTopmostWhileOpen(flyoutGrouping);

            var contextMenuGrouping = new MenuItem { Header = Se.Language.Waveform.TimelineGroupTracksBy };
            foreach (var item in MakeTimelineGroupingMenuItems(timelineTracks, groupingItems, SyncGroupingChecks))
            {
                contextMenuGrouping.Items.Add(item);
            }

            var contextAddTrackSeparator = new Separator();
            var contextAddTrackItem = MakeAddTrackMenuItem();
            contextMenuGrouping.Items.Add(contextAddTrackSeparator);
            contextMenuGrouping.Items.Add(contextAddTrackItem);
            addTrackControls.Add(contextAddTrackSeparator);
            addTrackControls.Add(contextAddTrackItem);
            vm.AudioVisualizer.MenuFlyout.Opening += (_, _) => UpdateAddTrackVisibility();
            UpdateAddTrackVisibility();

            vm.AudioVisualizer.MenuFlyout.Items.Add(new Separator());
            vm.AudioVisualizer.MenuFlyout.Items.Add(contextMenuGrouping);
            FrequentMenuCommands.Watch(vm, contextMenuGrouping, "Waveform/Grouping");
        }

        var sortableButtons = MakeCustomSortableButtons(
            settings,
            buttonPlay,
            buttonPlaySelectedLines,
            buttonPlaySelectedLinesRepeat,
            buttonPlayNext,
            buttonTextPrevious,
            buttonTextPlay,
            buttonTextPause,
            buttonTextNext,
            buttonNew,
            buttonSetStartAndOffsetTheRest,
            panelMoveSelectedLines,
            panelMoveSelectedLinesAndFollowing,
            panelMoveAllLines,
            buttonSetStart,
            buttonSetEnd,
            buttonSetEndAndGoToNext,
            buttonPlayFromJustBeforeText,
            buttonRemoveBlankLines,
            panelHorizontalZoom,
            panelVerticalZoom,
            sliderPosition,
            timeCodePosition,
            panelAudioTrack,
            panelSpeed,
            toggleButtonAutoSelectOnPlay,
            toggleButtonCenter,
            toggleButtonEditOriginal,
            panelVideoSeek,
            textBoxInitialText,
            panelRuleProfile,
            buttonMore,
            buttonTimelineGrouping
        );
        foreach (var sortedButton in sortableButtons)
        {
            if (sortedButton.Control != null)
            {
                controlsPanel.Children.Add(sortedButton.Control);
            }
        }

        mainGrid.Children.Add(controlsPanel);
        Grid.SetRow(controlsPanel, 1);

        DragDrop.SetAllowDrop(vm.AudioVisualizer, true);
        vm.AudioVisualizer.AddHandler(DragDrop.DragOverEvent, vm.VideoOnDragOver, RoutingStrategies.Bubble);
        vm.AudioVisualizer.AddHandler(DragDrop.DropEvent, vm.VideoOnDrop, RoutingStrategies.Bubble);

        // A named region groups the waveform toolbar and zoom sliders for screen readers (#12087).
        mainGrid.WithAccessibleGroup(Se.Language.General.WaveformSpectrogram);

        return mainGrid;
    }

    /// <summary>
    /// The choice of how the editor-style layout splits the subtitles over rows - one row, or a
    /// row per layer, actor or style. It is offered twice, on the waveform toolbar and in the
    /// waveform's context menu (the toolbar can be hidden), so both sets of radio items are kept
    /// in step through <paramref name="allItems"/>.
    /// </summary>
    private static List<MenuItem> MakeTimelineGroupingMenuItems(
        TimelineTracks tracks,
        List<(MenuItem Item, TimelineTrackGrouping Grouping)> allItems,
        Action<TimelineTrackGrouping> syncGroupingChecks)
    {
        var choices = new (TimelineTrackGrouping Grouping, string Text)[]
        {
            (TimelineTrackGrouping.None, Se.Language.General.None),
            (TimelineTrackGrouping.Layer, Se.Language.General.Layer),
            (TimelineTrackGrouping.Actor, Se.Language.General.Actor),
            (TimelineTrackGrouping.Style, Se.Language.General.Style),
        };

        var items = new List<MenuItem>();
        foreach (var choice in choices)
        {
            var item = new MenuItem
            {
                Name = choice.Grouping.ToString(),
                Header = choice.Text,
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = tracks.Grouping == choice.Grouping,
            };
            item.Click += (_, _) =>
            {
                tracks.Grouping = choice.Grouping;
                Se.Settings.Waveform.TimelineTrackGrouping = choice.Grouping.ToString();
                syncGroupingChecks(choice.Grouping);
            };
            allItems.Add((item, choice.Grouping));
            items.Add(item);
        }

        return items;
    }

    // Keep the icon and slider on the same line and apply the margins to the whole item.
    private static StackPanel MakeZoomPanel(SeWaveformToolbarItem setting, Icon icon, Slider slider, TextBlock label)
    {
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(setting.LeftMargin, 0, setting.RightMargin, 0),
            Children = { icon, new StackPanel { Children = { slider, label }, VerticalAlignment = VerticalAlignment.Center } },
        };
    }

    private static SeWaveformToolbarItem GetToolbarSettingFor(SeWaveformToolbarItemType type)
    {
        return Se.Settings.Waveform.ToolbarItems.First(p => p.Type == type);
    }

    private const int MoveLinesButtonsPerDirection = 3;

    private static StackPanel MakeMoveLinesPanel(
        MainViewModel vm,
        MoveLinesScope scope,
        SeWaveformToolbarItem setting,
        string iconName,
        List<Action<List<ShortCut>>> refreshers)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(setting.LeftMargin, 0, setting.RightMargin, 0),
        };

        var backButtons = new List<Button>();
        var forwardButtons = new List<Button>();
        for (var i = 0; i < MoveLinesButtonsPerDirection; i++)
        {
            backButtons.Add(MakeMoveLinesButton(setting));
            forwardButtons.Add(MakeMoveLinesButton(setting));
        }

        panel.Children.AddRange(backButtons);
        panel.Children.Add(new Icon
        {
            Value = iconName,
            VerticalAlignment = VerticalAlignment.Center,
            // Unlike the other toolbar icons this one has no button around it, so give it the
            // size of a button icon plus its padding.
            FontSize = setting.FontSize + 6,
            Margin = new Thickness(3, 0, 3, 0),
        });
        panel.Children.AddRange(forwardButtons);

        if (!setting.IsVisible)
        {
            return panel; // not on the toolbar, so nothing to keep up to date
        }

        refreshers.Add(shortcuts =>
        {
            // Smallest step next to the icon, largest outermost: -1000 -100 -10 [icon] +10 +100 +1000.
            var steps = GetMoveLinesSteps(scope);
            for (var i = 0; i < MoveLinesButtonsPerDirection; i++)
            {
                UpdateMoveLinesButton(vm, scope, backButtons[MoveLinesButtonsPerDirection - 1 - i], steps, i, back: true, shortcuts);
                UpdateMoveLinesButton(vm, scope, forwardButtons[i], steps, i, back: false, shortcuts);
            }
        });

        return panel;
    }

    private static Button MakeMoveLinesButton(SeWaveformToolbarItem setting)
    {
        return new NonSpaceButton
        {
            FontSize = UiUtil.ScaledFontSize(setting.FontSize),
            MinWidth = 0,
            Padding = new Thickness(5, 2, 5, 2),
            Margin = new Thickness(1, 0, 1, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// <summary>
    /// The steps of a "move lines" button group, smallest first: slot 0 is the global "X ms" step,
    /// 1 and 2 the custom-milliseconds slots. Slots with the same milliseconds share one button
    /// (the lowest slot wins) and non-positive values get none.
    /// </summary>
    internal static List<(int Slot, int Ms)> GetMoveLinesSteps(MoveLinesScope scope)
    {
        var steps = new List<(int Slot, int Ms)>();
        for (var slot = 0; slot < MoveLinesButtonsPerDirection; slot++)
        {
            var ms = ShortcutsMain.GetMoveLinesMs(scope, slot);
            if (ms > 0 && !steps.Exists(p => p.Ms == ms))
            {
                steps.Add((slot, ms));
            }
        }

        return steps.OrderBy(p => p.Ms).ToList();
    }

    private static void UpdateMoveLinesButton(
        MainViewModel vm,
        MoveLinesScope scope,
        Button button,
        List<(int Slot, int Ms)> steps,
        int index,
        bool back,
        List<ShortCut> shortcuts)
    {
        button.IsVisible = index < steps.Count;
        if (!button.IsVisible)
        {
            return;
        }

        var (slot, ms) = steps[index];
        var l = Se.Language.Main.Waveform;
        var format = (scope, back) switch
        {
            (MoveLinesScope.Selected, true) => l.MoveSelectedLinesBackHint,
            (MoveLinesScope.Selected, false) => l.MoveSelectedLinesForwardHint,
            (MoveLinesScope.SelectedAndForward, true) => l.MoveSelectedLinesAndFollowingBackHint,
            (MoveLinesScope.SelectedAndForward, false) => l.MoveSelectedLinesAndFollowingForwardHint,
            (MoveLinesScope.All, true) => l.MoveAllLinesBackHint,
            _ => l.MoveAllLinesForwardHint,
        };

        // Fill in the milliseconds but keep "{0}" for the shortcut keys MakeToolTip adds.
        var hint = string.Format(format, ms.ToString("#,###,##0"), "{0}");

        button.Content = (back ? "-" : "+") + ms.ToString(CultureInfo.InvariantCulture);
        button.Command = ShortcutsMain.GetMoveLinesCommand(vm, scope, slot, back);
        if (Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(button, UiUtil.MakeToolTip(hint, shortcuts, ShortcutsMain.GetMoveLinesCommandName(scope, slot, back)));
        }

        // The content is just "-100", so give screen readers the full action.
        AutomationProperties.SetName(button, string.Format(hint, string.Empty).TrimEnd());
    }

    private static List<SortedControl> MakeCustomSortableButtons(
        SeWaveform settings,
        Button buttonPlay,
        Button buttonPlaySelectedLines,
        Button buttonPlaySelectedLinesRepeat,
        Button buttonPlayNext,
        Button buttonTextPrevious,
        Button buttonTextPlay,
        Button buttonTextPause,
        Button buttonTextNext,
        Button buttonNew,
        Button buttonSetStartAndOffsetTheRest,
        StackPanel panelMoveSelectedLines,
        StackPanel panelMoveSelectedLinesAndFollowing,
        StackPanel panelMoveAllLines,
        Button buttonSetStart,
        NonSpaceButton buttonSetEnd,
        Button buttonSetEndAndGoToNext,
        Button buttonPlayFromJustBeforeText,
        Button buttonRemoveBlankLines,
        StackPanel panelHorizontalZoom,
        StackPanel panelVerticalZoom,
        Slider sliderPosition,
        TimeCodeUpDown timeCodePosition,
        StackPanel panelAudioTrack,
        StackPanel panelSpeed,
        ToggleButton toggleButtonAutoSelectOnPlay,
        ToggleButton toggleButtonCenter,
        ToggleButton toggleButtonEditOriginal,
        StackPanel panelVideoSeek,
        TextBox textBoxInitialText,
        StackPanel panelRuleProfile,
        Button buttonMore,
        Button? buttonTimelineGrouping)
    {
        var toolbarButtonForSort = new List<SortedControl>();

        foreach (var item in settings.ToolbarItems)
        {
            if (!item.IsVisible)
            {
                continue;
            }

            switch (item.Type)
            {
                case SeWaveformToolbarItemType.Play:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonPlay });
                    break;
                case SeWaveformToolbarItemType.PlaySelection:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonPlaySelectedLines });
                    break;
                case SeWaveformToolbarItemType.Repeat:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonPlaySelectedLinesRepeat });
                    break;
                case SeWaveformToolbarItemType.PlayNext:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonPlayNext });
                    break;
                case SeWaveformToolbarItemType.TextPrevious:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonTextPrevious });
                    break;
                case SeWaveformToolbarItemType.TextPlay:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonTextPlay });
                    break;
                case SeWaveformToolbarItemType.TextPause:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonTextPause });
                    break;
                case SeWaveformToolbarItemType.TextNext:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonTextNext });
                    break;
                case SeWaveformToolbarItemType.New:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonNew });
                    break;
                case SeWaveformToolbarItemType.SetStartAndOffsetTheRest:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonSetStartAndOffsetTheRest });
                    break;
                case SeWaveformToolbarItemType.MoveSelectedLines:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = panelMoveSelectedLines });
                    break;
                case SeWaveformToolbarItemType.MoveSelectedLinesAndFollowing:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = panelMoveSelectedLinesAndFollowing });
                    break;
                case SeWaveformToolbarItemType.MoveAllLines:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = panelMoveAllLines });
                    break;
                case SeWaveformToolbarItemType.SetStart:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonSetStart });
                    break;
                case SeWaveformToolbarItemType.SetEnd:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonSetEnd });
                    break;
                case SeWaveformToolbarItemType.SetEndAndGoToNext:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonSetEndAndGoToNext });
                    break;
                case SeWaveformToolbarItemType.PlayFromJustBeforeText:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonPlayFromJustBeforeText });
                    break;
                case SeWaveformToolbarItemType.RemoveBlankLines:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonRemoveBlankLines });
                    break;
                case SeWaveformToolbarItemType.HorizontalZoom:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = panelHorizontalZoom });
                    break;
                case SeWaveformToolbarItemType.VerticalZoom:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = panelVerticalZoom });
                    break;
                case SeWaveformToolbarItemType.VideoPositionSlider:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = sliderPosition });
                    break;
                case SeWaveformToolbarItemType.VideoPositionText:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = timeCodePosition });
                    break;
                case SeWaveformToolbarItemType.AudioTrackPicker:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = panelAudioTrack });
                    break;
                case SeWaveformToolbarItemType.PlaybackSpeed:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = panelSpeed });
                    break;
                case SeWaveformToolbarItemType.AutoSelectOnPlay:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = toggleButtonAutoSelectOnPlay });
                    break;
                case SeWaveformToolbarItemType.Center:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = toggleButtonCenter });
                    break;
                case SeWaveformToolbarItemType.EditOriginalTiming:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = toggleButtonEditOriginal });
                    break;
                case SeWaveformToolbarItemType.VideoSeek:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = panelVideoSeek });
                    break;
                case SeWaveformToolbarItemType.More:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonMore });
                    break;
                case SeWaveformToolbarItemType.InitialText:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = textBoxInitialText });
                    break;
                case SeWaveformToolbarItemType.RuleProfile:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = panelRuleProfile });
                    break;
                case SeWaveformToolbarItemType.TimelineTrackGrouping:
                    // Null outside the editor-style layout: there are no rows to group.
                    if (buttonTimelineGrouping != null)
                    {
                        toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = buttonTimelineGrouping });
                    }

                    break;
                case SeWaveformToolbarItemType.LineBreak1:
                case SeWaveformToolbarItemType.LineBreak2:
                    toolbarButtonForSort.Add(new SortedControl { Sort = item.SortOrder, Control = new WrapPanelLineBreak() });
                    break;
            }
        }

        return toolbarButtonForSort.OrderBy(p => p.Sort).ToList();
    }

    /// <summary>
    /// Moves what a loaded waveform holds to the control replacing it (the renderer setting was
    /// changed). The paragraphs, the selection and the cursor are not copied - the position timer
    /// pushes those again on its next tick. The spectrogram object is handed over rather than
    /// copied, and the control it came from is discarded without disposing it.
    /// </summary>
    private static void CarryOverWaveformState(AudioVisualizer from, AudioVisualizer to)
    {
        to.WavePeaks = from.WavePeaks;
        to.SetSpectrogram(from.GetSpectrogram());
        to.SetDisplayMode(from.GetDisplayMode());
        to.ShotChanges = from.ShotChanges;
        to.Chapters = from.Chapters;
        to.ZoomFactor = from.ZoomFactor;
        to.VerticalZoomFactor = from.VerticalZoomFactor;
        to.StartPositionSeconds = from.StartPositionSeconds;
        to.CurrentVideoPositionSeconds = from.CurrentVideoPositionSeconds;

        // A video without a waveform yet shows the "Generate waveform" / "Use empty waveform"
        // buttons; they live on the control, so the new one has to keep offering them.
        to.ShowClickToGenerateHint = from.ShowClickToGenerateHint;
        to.ClickToGenerateText = from.ClickToGenerateText;
        to.UseEmptyWaveformText = from.UseEmptyWaveformText;
    }

    internal static string GetWaveformDrawStyleName(WaveformDrawStyle style) => style switch
    {
        WaveformDrawStyle.Fancy => Se.Language.Waveform.WaveformDrawStyleFancy,
        WaveformDrawStyle.Ribbon => Se.Language.Waveform.WaveformDrawStyleRibbon,
        WaveformDrawStyle.Pens => Se.Language.Waveform.WaveformDrawStylePens,
        _ => Se.Language.General.Classic,
    };

    public static WaveformDrawStyle GetWaveformDrawStyle(string waveformDrawStyle)
    {
        if (string.Equals(waveformDrawStyle, "Pulse", StringComparison.OrdinalIgnoreCase))
        {
            return WaveformDrawStyle.Pens;
        }

        if (Enum.TryParse<WaveformDrawStyle>(waveformDrawStyle, ignoreCase: true, out var value) && Enum.IsDefined(value))
        {
            return value;
        }

        return WaveformDrawStyle.Classic;
    }
}