using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

/// <summary>
/// Builds and maintains the native macOS menu bar.
///
/// Avalonia routes NativeMenu.SetMenu calls differently depending on the target:
///   - SetMenu(Application, menu) → _factory.SetAppMenu()  → the "Subtitle Edit" app menu dropdown only
///   - SetMenu(Window, menu)      → avnWindow.SetMainMenu() → the full NSMenuBar with separate menus
///
/// Two-phase init:
///   SetupAppMenu + MakeStructure: called from Program.cs after SetupMainWindow.
///     The Window-level menu creates the full NSMenuBar (File, Edit, etc.).
///     The Application-level menu populates the App menu (About, Preferences).
///   Sync: called from MainViewModel.OnLoaded to wire up initial states,
///     gestures, PropertyChanged subscriptions, and dynamic submenus.
///
/// Post-init updaters (called as state changes):
///   Rebuild: rebuilds the full structure after a language switch.
///   UpdateShortcuts: re-resolves gestures after shortcut settings change.
///   UpdateRecentFiles / UpdatePluginsMenu / UpdateAudioTracksMenu: refresh
///     dynamic submenus on demand.
/// </summary>
public static class InitNativeMacMenu
{
    /// <summary>
    /// All state for one window's menu bar. With File &gt; New window there are several
    /// editor windows at once, each with its own NSMenuBar (macOS shows the focused
    /// window's menu) bound to its own MainViewModel, so nothing here can be app-global.
    /// </summary>
    private sealed class MenuState
    {
        public readonly List<(Func<MainViewModel, IRelayCommand> GetCmd, NativeMenuItem Item)> GestureItems = [];
        // IsVisible maps directly to NSMenuItem.setHidden: via Avalonia's SetIsVisible vtable slot.
        // IsEnabled has no equivalent vtable slot; it only reaches the native layer through the
        // SetAction predicate, which macOS never calls for container items (submenu, no action).
        // All items here were IsVisible bindings in InitMenu.cs, so IsVisible is the correct mapping.
        public readonly List<(NativeMenuItem Item, Func<MainViewModel, bool> IsVisible, string[] Props)> Visibilities = [];
        public readonly List<(NativeMenuItem Item, Func<MainViewModel, bool> IsChecked, string[] Props)> Toggles = [];
        public readonly List<(NativeMenuItem Item, Func<MainViewModel, string> GetHeader, string[] Props)> DynamicHeaders = [];
        public PropertyChangedEventHandler? Handler;

        public NativeMenuItem? ReopenItem;
        public NativeMenuItem? RecentVideosItem;
        public NativeMenuItem? PluginsItem;
        public NativeMenuItem? AudioTracksItem;
        public NativeMenuItem? WindowListItem;

        // The real VM instance, set by Sync(), used by all lazy click handlers.
        // MainViewModel is AddTransient in DI, so GetService() returns a new instance;
        // we must hold a reference to the specific instance that owns this window.
        public MainViewModel? Vm;

        public Window? Window;
        public NativeMenu? Root;

        public NativeMenuItem? FullScreenItem;
        public bool FullScreenHeaderSubscribed;
    }

    // One state per open editor window, in creation order.
    private static readonly List<MenuState> _states = [];

    // The state whose window was most recently activated; the app menu (About,
    // Preferences: global, not per window) routes its commands here.
    private static MenuState? _active;

    // The state whose structure MakeStructure is currently building; the Item/
    // Conditional/Toggle helpers register into it (UI thread only, build is synchronous).
    private static MenuState? _building;

    // Windows-menu ownership: when MacWindowsMenuInterop manages to register our
    // "Window" submenu as NSApplication.windowsMenu, AppKit populates it (and mirrors
    // it into the Dock icon's menu), and we must never mutate it again, since changing
    // the NativeMenu would rebuild the NSMenu and wipe AppKit's entries. Until the
    // first registration attempt resolves, the menu stays empty; on failure the manual
    // list below takes over.
    private static bool _appKitOwnsWindowsMenu;
    private static bool _windowsMenuInteropFailed;

    // ── App menu ─────────────────────────────────────────────────────────────
    // Called from Program.cs. Sets the "Subtitle Edit" app dropdown contents, including the
    // standard Services/Hide/Quit items (Avalonia's own are turned off, see Program.cs).

    public static void SetupAppMenu(Application app)
    {
        var appMenu = new NativeMenu();

        var aboutItem = new NativeMenuItem(Clean(Se.Language.Help.AboutSubtitleEdit));
        aboutItem.Click += (_, _) => GetVm()?.ShowAboutCommand.Execute(null);
        appMenu.Items.Add(aboutItem);

        var checkForUpdatesItem = new NativeMenuItem(Clean(Se.Language.Main.Menu.CheckForUpdates));
        checkForUpdatesItem.Click += (_, _) => GetVm()?.ShowCheckForUpdatesCommand.Execute(null);
        appMenu.Items.Add(checkForUpdatesItem);
        appMenu.Items.Add(new NativeMenuItemSeparator());

        var prefsItem = new NativeMenuItem(Clean(Se.Language.Main.Menu.Settings));
        prefsItem.Gesture = new KeyGesture(Key.OemComma, KeyModifiers.Meta);
        prefsItem.Click += (_, _) => GetVm()?.CommandShowSettingsCommand.Execute(null);
        appMenu.Items.Add(prefsItem);

        AddStandardAppMenuItems(appMenu, app.Name ?? "Subtitle Edit");

        NativeMenu.SetMenu(app, appMenu);
    }

    // Avalonia's own Services/Hide/Hide Others/Show All/Quit items have hard-coded English titles,
    // so they are turned off in Program.cs (MacOSPlatformOptions.DisableDefaultApplicationMenuItems)
    // and added here with the UI translation. They do what Avalonia's did.
    private static void AddStandardAppMenuItems(NativeMenu appMenu, string appName)
    {
        var l = Se.Language.Main.Menu;

        appMenu.Items.Add(new NativeMenuItemSeparator());
        var servicesMenu = new NativeMenu();
        if (ServicesSubmenuProperty != null)
        {
            // Marks the submenu as NSApplication.servicesMenu, so macOS fills it.
            servicesMenu.SetValue(ServicesSubmenuProperty, true);
        }

        appMenu.Items.Add(new NativeMenuItem(Literal(l.MacServices)) { Menu = servicesMenu });

        appMenu.Items.Add(new NativeMenuItemSeparator());
        var hideItem = new NativeMenuItem(Literal(string.Format(l.MacHideX, appName)))
        {
            Gesture = new KeyGesture(Key.H, KeyModifiers.Meta),
        };
        hideItem.Click += (_, _) => MacAppCommandsInterop.HideApp();
        appMenu.Items.Add(hideItem);

        var hideOthersItem = new NativeMenuItem(Literal(l.MacHideOthers))
        {
            Gesture = new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt),
        };
        hideOthersItem.Click += (_, _) => MacAppCommandsInterop.HideOtherApps();
        appMenu.Items.Add(hideOthersItem);

        var showAllItem = new NativeMenuItem(Literal(l.MacShowAll));
        showAllItem.Click += (_, _) => MacAppCommandsInterop.ShowAllApps();
        appMenu.Items.Add(showAllItem);

        appMenu.Items.Add(new NativeMenuItemSeparator());
        var quitItem = new NativeMenuItem(Literal(string.Format(l.MacQuitX, appName)))
        {
            Gesture = new KeyGesture(Key.Q, KeyModifiers.Meta),
        };
        quitItem.Click += (_, _) =>
        {
            MainWindowFactory.QuitRequested = true;
            switch (Application.Current?.ApplicationLifetime)
            {
                case Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop:
                    desktop.TryShutdown();
                    break;
                case Avalonia.Controls.ApplicationLifetimes.IControlledApplicationLifetime controlled:
                    controlled.Shutdown();
                    break;
            }
        };
        appMenu.Items.Add(quitItem);
    }

    // Avalonia.Native keeps the "this is the Services menu" marker on an internal class; look it
    // up once. Without it the Services item is still shown, only empty.
    private static readonly AvaloniaProperty? ServicesSubmenuProperty = FindServicesSubmenuProperty();

    private static AvaloniaProperty? FindServicesSubmenuProperty()
    {
        try
        {
            return Type.GetType("Avalonia.Native.MacOSNativeMenuCommands, Avalonia.Native")
                ?.GetField("IsServicesSubmenuProperty", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                ?.GetValue(null) as AvaloniaProperty;
        }
        catch
        {
            return null;
        }
    }

    // ── Full NSMenuBar ────────────────────────────────────────────────────────
    // MakeStructure populates the root NativeMenu (passed in from Program.cs)
    // with all top-level menus. Called before NativeMenu.SetMenu(window, root).
    // Commands use lazy VM resolution since the ViewModel may not be ready yet.

    public static void MakeStructure(NativeMenu root, Window window)
    {
        var state = _states.FirstOrDefault(s => ReferenceEquals(s.Window, window));
        if (state == null)
        {
            state = new MenuState { Window = window };
            _states.Add(state);
            _active ??= state;

            window.Activated += (_, _) =>
            {
                _active = state;

                // Runs after Avalonia has installed this window's NSMenuBar. Success
                // means AppKit owns the Window menu contents (and feeds the Dock's
                // window list) from here on.
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (MacWindowsMenuInterop.TryRegisterWindowsMenu(
                            Clean(Se.Language.Main.Menu.WindowTitle),
                            _states.Select(menuState => menuState.Window).OfType<Window>()))
                    {
                        _appKitOwnsWindowsMenu = true;
                    }
                    else if (!_appKitOwnsWindowsMenu)
                    {
                        _windowsMenuInteropFailed = true;
                        UpdateWindowMenus();
                    }

                    MacHelpSearchInterop.TryRegisterHelpMenu(Clean(Se.Language.Main.Menu.HelpTitle));
                    InstallDockMenu();
                }, Avalonia.Threading.DispatcherPriority.Background);
            };
            window.Closed += (_, _) =>
            {
                if (state.Vm != null && state.Handler != null)
                {
                    state.Vm.PropertyChanged -= state.Handler;
                }

                _states.Remove(state);
                if (ReferenceEquals(_active, state))
                {
                    _active = _states.LastOrDefault();
                }

                UpdateWindowMenus();
            };
        }

        state.Root = root;
        state.GestureItems.Clear();
        state.Visibilities.Clear();
        state.Toggles.Clear();
        state.DynamicHeaders.Clear();

        _building = state;

        var l = Se.Language.Main.Menu;

        // ── File ──────────────────────────────────────────────────────────────
        var fileItems = new NativeMenu();
        fileItems.Items.Add(Item(Clean(l.New), v => v.CommandFileNewCommand));
        fileItems.Items.Add(Conditional(Clean(l.NewKeepVideo), v => v.CommandFileNewKeepVideoCommand,
            v => v.IsVideoLoaded, nameof(MainViewModel.IsVideoLoaded)));
        fileItems.Items.Add(Item(Clean(l.NewWindow), v => v.CommandFileNewWindowCommand));
        fileItems.Items.Add(WindowActionItem(Clean(l.CloseWindow), state,
            new KeyGesture(Key.W, KeyModifiers.Meta), w => w.Close()));
        fileItems.Items.Add(new NativeMenuItemSeparator());
        fileItems.Items.Add(Item(Clean(l.Open), v => v.CommandFileOpenCommand));
        fileItems.Items.Add(Conditional(Clean(l.OpenKeepVideo), v => v.CommandFileOpenKeepVideoCommand,
            v => v.IsVideoLoaded, nameof(MainViewModel.IsVideoLoaded)));
        fileItems.Items.Add(Conditional(Clean(l.OpenOriginal), v => v.FileOpenOriginalCommand,
            v => !v.ShowColumnOriginalText, nameof(MainViewModel.ShowColumnOriginalText)));
        var editOriginalItem = Toggle(Clean(l.EditOriginalSubtitle), v => v.ToggleEditOriginalModeCommand,
            v => v.IsEditOriginalMode, nameof(MainViewModel.IsEditOriginalMode));
        state.Visibilities.Add((editOriginalItem, v => v.ShowColumnOriginalText, [nameof(MainViewModel.ShowColumnOriginalText)]));
        fileItems.Items.Add(editOriginalItem);
        fileItems.Items.Add(Conditional(Clean(l.CloseOriginal), v => v.FileCloseOriginalCommand,
            v => v.ShowColumnOriginalText, nameof(MainViewModel.ShowColumnOriginalText)));
        // Hidden for a read-only original - see the same item in InitMenu (issue #13449).
        fileItems.Items.Add(Conditional(Clean(l.CloseTranslation), v => v.FileCloseTranslationCommand,
            v => v.CanEditOriginal, nameof(MainViewModel.CanEditOriginal)));

        state.ReopenItem = new NativeMenuItem(Clean(l.Reopen)) { Menu = new NativeMenu() };
        fileItems.Items.Add(state.ReopenItem);
        fileItems.Items.Add(Item(Clean(l.RestoreAutoBackup), v => v.ShowRestoreAutoBackupCommand));
        fileItems.Items.Add(new NativeMenuItemSeparator());
        fileItems.Items.Add(Item(Clean(l.Save), v => v.CommandFileSaveCommand));
        fileItems.Items.Add(Item(Clean(l.SaveAs), v => v.CommandFileSaveAsCommand));
        fileItems.Items.Add(Conditional(Clean(l.SaveOriginal), v => v.CommandFileSaveOriginalCommand,
            v => v.CanEditOriginal, nameof(MainViewModel.CanEditOriginal)));
        fileItems.Items.Add(Conditional(Clean(l.SaveOriginalAs), v => v.CommandFileSaveOriginalAsCommand,
            v => v.CanEditOriginal, nameof(MainViewModel.CanEditOriginal)));
        fileItems.Items.Add(new NativeMenuItemSeparator());

        var filePropsItem = new NativeMenuItem(string.Empty);
        filePropsItem.Click += (_, _) => state.Vm?.FilePropertiesShowCommand.Execute(null);
        state.DynamicHeaders.Add((filePropsItem, v => Clean(v.FilePropertiesText), [nameof(MainViewModel.FilePropertiesText)]));
        state.Visibilities.Add((filePropsItem, v => v.IsFilePropertiesVisible, [nameof(MainViewModel.IsFilePropertiesVisible)]));
        fileItems.Items.Add(filePropsItem);

        fileItems.Items.Add(Item(Clean(l.OpenContainingFolder), v => v.OpenContainingFolderCommand));
        fileItems.Items.Add(Item(Clean(l.Compare), v => v.ShowCompareCommand));
        fileItems.Items.Add(Item(Clean(l.Statistics), v => v.ShowStatisticsCommand));
        fileItems.Items.Add(new NativeMenuItemSeparator());

        var lImport = Se.Language.File.Import;
        var importItems = new NativeMenu();
        importItems.Items.Add(Item(Clean(lImport.SubtitleWithManuallyChosenEncodingDotDotDot), v => v.ShowImportSubtitleWithManuallyChosenEncodingCommand));
        importItems.Items.Add(new NativeMenuItemSeparator());
        importItems.Items.Add(Item(Clean(lImport.ImageBasedSubtitleForOcrDotDotDot), v => v.ImportImageSubtitleForOcrCommand));
        importItems.Items.Add(Item(Clean(lImport.DvdSubtitlesDotDotDot), v => v.ImportDvdSubtitlesCommand));
        importItems.Items.Add(Item(Clean(lImport.ImageBasedSubtitleForEditDotDotDot), v => v.ImportImageSubtitleForEditCommand));
        importItems.Items.Add(Item(Clean(lImport.ImagesForOcrDotDotDot), v => v.ImportImagesCommand));
        importItems.Items.Add(Item(Clean(lImport.PlainTextDotDotDot), v => v.ImportPlainTextCommand));
        importItems.Items.Add(Item(Clean(lImport.CsvXlsxCustomColumnsDotDotDot), v => v.ImportCsvXlsxCustomColumnsCommand));
        importItems.Items.Add(new NativeMenuItemSeparator());
        importItems.Items.Add(Item(Clean(lImport.TimeCodesDotDotDot), v => v.ImportTimeCodesCommand));
        importItems.Items.Add(Item(Clean(lImport.FormattingDotDotDot), v => v.ImportStylingCommand));
        fileItems.Items.Add(new NativeMenuItem(Clean(l.Import)) { Menu = importItems });

        var lExport = Se.Language.File.Export;
        var exportItems = new NativeMenu();
        exportItems.Items.Add(Item(Se.Language.General.BluRaySup, v => v.ExportBluRaySupCommand));
        exportItems.Items.Add(Item(Se.Language.General.BdnXml, v => v.ExportBdnXmlCommand));
        exportItems.Items.Add(Item(Se.Language.General.BdnXml8Bit, v => v.ExportBdnXml8BitCommand));
        exportItems.Items.Add(Item(lExport.TitleExportImscImage, v => v.ExportImscImageCommand));
        exportItems.Items.Add(Item(new CapMakerPlus().Name, v => v.ExportCapMakerPlusCommand));
        exportItems.Items.Add(Item(CheetahCaption.NameOfFormat, v => v.ExportCheetahCaptionCommand));
        exportItems.Items.Add(Item(lExport.TitleExportCheetahCaptionOld, v => v.ExportCheetahCaptionOldCommand));
        exportItems.Items.Add(Item(Cavena890.NameOfFormat, v => v.ExportCavena890Command));
        exportItems.Items.Add(Item(lExport.TitleExportDvbTeletext, v => v.ExportDvbTeletextCommand));
        exportItems.Items.Add(Item(lExport.TitleExportDCinemaInteropPng, v => v.ExportDCinemaInteropPngCommand));
        exportItems.Items.Add(Item(lExport.TitleExportDCinemaSmpte2014Png, v => v.ExportDCinemaSmpte2014PngCommand));
        exportItems.Items.Add(Item(lExport.TitleExportDCinemaSmpte2014PngMxf, v => v.ExportDCinemaSmpte2014PngMxfCommand));
        exportItems.Items.Add(Item(lExport.TitleExportDCinemaSmpte2014Mxf, v => v.ExportDCinemaSmpte2014MxfCommand));
        exportItems.Items.Add(Item(Ebu.NameOfFormat, v => v.ExportEbuStlCommand));
        exportItems.Items.Add(Item(lExport.TitleExportDostPng, v => v.ExportDostPngCommand));
        exportItems.Items.Add(Item(lExport.TitleExportDvdSup, v => v.ExportDvdSupCommand));
        exportItems.Items.Add(Item(lExport.TitleExportFcpImage, v => v.ExportFcpPngCommand));
        exportItems.Items.Add(Item(Se.Language.General.ImagesWithTimeCode, v => v.ExportImagesWithTimeCodeCommand));
        exportItems.Items.Add(Item(Pac.NameOfFormat, v => v.ExportPacCommand));
        exportItems.Items.Add(Item(new PacUnicode().Name, v => v.ExportPacUnicodeCommand));
        exportItems.Items.Add(Item(lExport.TitleExportVobSub, v => v.ExportVobSubCommand));
        exportItems.Items.Add(Item(lExport.TitleExportWebVttThumbnails, v => v.ExportWebVttThumbnailsCommand));
        exportItems.Items.Add(new NativeMenuItemSeparator());
        exportItems.Items.Add(Item(Clean(lExport.CustomTextFormatsDotDotDot), v => v.ShowExportCustomTextFormatCommand));
        exportItems.Items.Add(Item(Clean(lExport.PlainTextDotDotDot), v => v.ShowExportPlainTextCommand));
        exportItems.Items.Add(Item(Clean(lExport.DialogueListDotDotDot), v => v.ShowExportDialogueListCommand));
        exportItems.Items.Add(Item(Clean(lExport.ForcedLinesOnlyDotDotDot), v => v.SaveForcedLinesAsCommand));
        fileItems.Items.Add(new NativeMenuItem(Clean(l.Export)) { Menu = exportItems });

        // ── Edit ──────────────────────────────────────────────────────────────
        var editItems = new NativeMenu();
        editItems.Items.Add(Item(Clean(l.Undo), v => v.UndoCommand));
        editItems.Items.Add(Item(Clean(l.Redo), v => v.RedoCommand));
        editItems.Items.Add(Item(Clean(l.ShowHistory), v => v.ShowHistoryCommand));
        editItems.Items.Add(new NativeMenuItemSeparator());
        editItems.Items.Add(Item(Clean(l.Find), v => v.ShowFindCommand));
        editItems.Items.Add(Item(Clean(l.FindNext), v => v.FindNextCommand));
        editItems.Items.Add(Item(Clean(l.Replace), v => v.ShowReplaceCommand));
        editItems.Items.Add(Item(Clean(l.MultipleReplace), v => v.ShowMultipleReplaceCommand));
        editItems.Items.Add(Item(Clean(l.GoToLineNumber), v => v.ShowGoToLineCommand));
        editItems.Items.Add(Item(Clean(l.CommandPalette), v => v.ShowCommandPaletteCommand));
        editItems.Items.Add(new NativeMenuItemSeparator());
        editItems.Items.Add(Toggle(Clean(l.RightToLeftMode), v => v.RightToLeftToggleCommand,
            v => v.IsRightToLeftEnabled, nameof(MainViewModel.IsRightToLeftEnabled)));
        editItems.Items.Add(Item(Clean(l.FixRightToLeftViaUnicodeControlCharacters), v => v.FixRightToLeftViaUnicodeControlCharactersCommand));
        editItems.Items.Add(Item(Clean(l.RemoveUnicodeControlCharacters), v => v.RemoveUnicodeControlCharactersCommand));
        editItems.Items.Add(Item(Clean(l.ReverseRightToLeftStartEnd), v => v.ReverseRightToLeftStartEndCommand));
        editItems.Items.Add(new NativeMenuItemSeparator());
        editItems.Items.Add(Item(Clean(l.ModifySelectionDotDotDot), v => v.ShowModifySelectionCommand));
        editItems.Items.Add(Item(Clean(Se.Language.General.InvertSelection), v => v.InverseSelectionCommand));
        editItems.Items.Add(Item(Clean(Se.Language.General.SelectAll), v => v.SelectAllLinesCommand));

        // ── Tools ─────────────────────────────────────────────────────────────
        var toolsList = new List<NativeMenuItem>
        {
            Item(Clean(l.AdjustDurations), v => v.ShowToolsAdjustDurationsCommand),
            Item(Clean(l.ApplyDurationLimits), v => v.ShowApplyDurationLimitsCommand),
            Item(Clean(l.BatchConvert), v => v.ShowToolsBatchConvertCommand),
            Item(Clean(l.BeautifyTimeCodes), v => v.ShowBeautifyTimeCodesCommand),
            Item(Clean(l.ImproveTimeCodes), v => v.ShowImproveTimeCodesCommand),
            Item(Clean(l.BridgeGaps), v => v.ShowBridgeGapsCommand),
            Item(Clean(l.ApplyMinGap), v => v.ShowApplyMinGapCommand),
            Item(Clean(l.ChangeCasing), v => v.ShowToolsChangeCasingCommand),
            Item(Clean(l.ChangeFormatting), v => v.ShowToolsChangeFormattingCommand),
            Item(Clean(l.FixCommonErrors), v => v.ShowToolsFixCommonErrorsCommand),
            Item(Clean(Se.Language.Tools.FixMarkup.Title + "..."), v => v.ShowToolsFixMarkupCommand),
            Item(Clean(l.CheckAndFixNetflixErrors), v => v.ShowToolsFixNetflixErrorsCommand),
            Item(Clean(l.ListErrors), v => v.ListErrorsCommand),
            Item(Clean(l.AiReview), v => v.ShowToolsAiReviewCommand),
            Item(Clean(l.MakeEmptyTranslationFromCurrentSubtitle), v => v.ToolsMakeEmptyTranslationFromCurrentSubtitleCommand),
            Item(Clean(l.MergeLinesWithSameText), v => v.ShowToolsMergeLinesWithSameTextCommand),
            Item(Clean(l.MergeLinesWithSameTimeCodes), v => v.ShowToolsMergeLinesWithSameTimeCodesCommand),
            Item(Clean(l.SplitBreakLongLines), v => v.ShowToolsSplitBreakLongLinesCommand),
            Item(Clean(l.MergeShortLines), v => v.ShowToolsMergeShortLinesCommand),
            Item(Clean(l.MergeContinuationLines), v => v.ShowToolsMergeContinuationLinesCommand),
            Item(Clean(l.SnapAllTimesToFrames), v => v.SnapAllTimesToFramesCommand),
            Item(Clean(l.MergeTwoSubtitles), v => v.ShowToolsMergeTwoSubtitlesCommand),
            Item(Clean(l.SortSubtitles), v => v.ShowSortByCommand),
            Item(Clean(l.Renumber), v => v.ShowToolsRenumberCommand),
            Item(Clean(l.RemoveTextForHearingImpaired), v => v.ShowToolsRemoveTextForHearingImpairedCommand),
            Item(Clean(l.ConvertActors), v => v.ShowToolsConvertActorsCommand),
            Conditional(Clean(Se.Language.General.RenameActors + "..."), v => v.RenameActorCommand,
                v => v.HasFormatActor, nameof(MainViewModel.HasFormatActor)),
            Item(Clean(l.RemoveUnicodeCharacters), v => v.ShowToolsRemoveUnicodeCharactersCommand),
        };
        var toolItems = new NativeMenu();
        foreach (var toolItem in toolsList.OrderBy(i => i.Header?.Replace("_", string.Empty)))
            toolItems.Items.Add(toolItem);
        toolItems.Items.Add(new NativeMenuItemSeparator());
        toolItems.Items.Add(Item(Clean(l.JoinSubtitles), v => v.ShowToolsJoinCommand));
        toolItems.Items.Add(Item(Clean(l.SplitSubtitle), v => v.ShowToolsSplitCommand));

        // ── Plugins ───────────────────────────────────────────────────────────
        state.PluginsItem = new NativeMenuItem(Clean(Se.Language.Plugins.Title)) { Menu = new NativeMenu() };

        // ── Spell Check ───────────────────────────────────────────────────────
        var spellItems = new NativeMenu();
        spellItems.Items.Add(Item(Clean(l.SpellCheck), v => v.ShowSpellCheckCommand));
        spellItems.Items.Add(Item(Clean(l.FindDoubleWords), v => v.ShowFindDoubleWordsCommand));
        spellItems.Items.Add(Item(Clean(l.FindDoubleLines), v => v.ShowFindDoubleLinesCommand));
        spellItems.Items.Add(new NativeMenuItemSeparator());
        spellItems.Items.Add(Item(Clean(l.AddNameToNamesList), v => v.ShowAddToNameListCommand));
        spellItems.Items.Add(Item(Clean(l.GetDictionaries), v => v.ShowSpellCheckDictionariesCommand));

        // ── Video ─────────────────────────────────────────────────────────────
        var videoItems = new NativeMenu();
        videoItems.Items.Add(Item(Clean(l.OpenVideo), v => v.CommandVideoOpenCommand));
        videoItems.Items.Add(Item(Clean(l.OpenVideoFromUrl), v => v.ShowVideoOpenFromUrlCommand));

        state.RecentVideosItem = new NativeMenuItem(Clean(Se.Language.Video.OpenRecentVideo)) { Menu = new NativeMenu() };
        videoItems.Items.Add(state.RecentVideosItem);

        videoItems.Items.Add(Conditional(Clean(l.CloseVideoFile), v => v.CommandVideoCloseCommand,
            v => v.IsVideoLoaded, nameof(MainViewModel.IsVideoLoaded)));

        // Same spot and wording as SE4's Video menu, so it can be found by anyone
        // looking for it there (#14389). Only meaningful with a video to draw on.
        // Stays available while a second subtitle is shown: opening again replaces it (#13492).
        videoItems.Items.Add(Conditional(Clean(Se.Language.Video.OpenSecondarySubtitleOnVideoPlayerDotDotDot), v => v.OpenSecondarySubtitleCommand,
            v => v.IsVideoLoaded, nameof(MainViewModel.IsVideoLoaded)));
        // Re-styles the current second subtitle without the file picker (#15110).
        // Shown whenever there is a second subtitle to edit.
        videoItems.Items.Add(Conditional(Clean(Se.Language.Video.EditSecondarySubtitleSettingsDotDotDot), v => v.EditSecondarySubtitleSettingsCommand,
            v => v.IsSubtitleSecondaryVisible, nameof(MainViewModel.IsSubtitleSecondaryVisible)));
        videoItems.Items.Add(Conditional(Clean(Se.Language.Video.RemoveSecondarySubtitleOnVideoPlayer), v => v.ClearSecondarySubtitleCommand,
            v => v.IsVideoLoaded && v.IsSubtitleSecondaryVisible, nameof(MainViewModel.IsVideoLoaded), nameof(MainViewModel.IsSubtitleSecondaryVisible)));

        state.AudioTracksItem = new NativeMenuItem(Clean(l.AudioTracks)) { Menu = new NativeMenu() };
        state.Visibilities.Add((state.AudioTracksItem, v => v.IsAudioTracksVisible, [nameof(MainViewModel.IsAudioTracksVisible)]));
        videoItems.Items.Add(state.AudioTracksItem);

        videoItems.Items.Add(new NativeMenuItemSeparator());
        videoItems.Items.Add(Item(Clean(Se.Language.Video.GoToVideoPositionDotDotDot), v => v.ShowGoToVideoPositionCommand));
        videoItems.Items.Add(new NativeMenuItemSeparator());
        videoItems.Items.Add(Item(Clean(l.SpeechToText), v => v.ShowSpeechToTextWhisperCommand));
        videoItems.Items.Add(Item(Clean(l.TextToSpeech), v => v.ShowVideoTextToSpeechCommand));
        videoItems.Items.Add(Item(Clean(Se.Language.Video.TextToSpeech.SpeakFromCurrentLineDotDotDot), v => v.SpeakFromCurrentLineCommand));
        videoItems.Items.Add(Item(Clean(Se.Language.Video.TextToSpeech.PlayWithSpeechDotDotDot), v => v.PlayWithSpeechCommand));
        videoItems.Items.Add(Item(Clean(Se.Language.Video.TextToSpeech.VoiceManagerMenuItem), v => v.ShowVideoVoiceManagerCommand));
        videoItems.Items.Add(Item(Clean(l.VideoOcr), v => v.ShowVideoOcrCommand));
        videoItems.Items.Add(new NativeMenuItemSeparator());
        videoItems.Items.Add(Item(Clean(l.GenerateBurnIn), v => v.ShowVideoBurnInCommand));
        videoItems.Items.Add(Item(Clean(l.GenerateTransparent), v => v.ShowVideoTransparentSubtitlesCommand));
        videoItems.Items.Add(Item(Clean(Se.Language.Video.GenerateBlankVideoDotDotDot), v => v.VideoGenerateBlankCommand));
        videoItems.Items.Add(Item(Clean(Se.Language.Video.EmbedSubtitlesDotDotDot), v => v.VideoEmbedCommand));
        videoItems.Items.Add(Item(Clean(Se.Language.Video.SyncAudioTrackDotDotDot), v => v.ShowSyncAudioTrackCommand));
        videoItems.Items.Add(new NativeMenuItemSeparator());
        videoItems.Items.Add(Item(Clean(Se.Language.Video.Chapters.ChaptersDotDotDot), v => v.ShowVideoChaptersCommand));
        videoItems.Items.Add(new NativeMenuItemSeparator());
        videoItems.Items.Add(Item(Clean(l.GenerateImportShotChanges), v => v.ShowShotChangesSubtitlesCommand));
        videoItems.Items.Add(Conditional(Clean(l.ListShotChanges), v => v.ShowShotChangesListCommand,
            v => v.ShowShotChangesListMenuItem, nameof(MainViewModel.ShowShotChangesListMenuItem)));
        videoItems.Items.Add(new NativeMenuItemSeparator());
        videoItems.Items.Add(Conditional(Clean(l.UndockVideoControls), v => v.VideoUndockControlsCommand,
            v => !v.AreVideoControlsUndocked, nameof(MainViewModel.AreVideoControlsUndocked)));
        videoItems.Items.Add(Conditional(Clean(l.UndockVideoOnly), v => v.VideoUndockVideoOnlyCommand,
            v => !v.AreVideoControlsUndocked, nameof(MainViewModel.AreVideoControlsUndocked)));
        videoItems.Items.Add(Conditional(Clean(l.UndockWaveformOnly), v => v.VideoUndockWaveformOnlyCommand,
            v => !v.AreVideoControlsUndocked, nameof(MainViewModel.AreVideoControlsUndocked)));
        videoItems.Items.Add(Conditional(Clean(l.UndockVideo), v => v.VideoUndockVideoOnlyCommand,
            v => v.IsUndockModeWaveformOnly, nameof(MainViewModel.IsUndockModeWaveformOnly)));
        videoItems.Items.Add(Conditional(Clean(l.UndockWaveform), v => v.VideoUndockWaveformOnlyCommand,
            v => v.IsUndockModeVideoOnly, nameof(MainViewModel.IsUndockModeVideoOnly)));
        videoItems.Items.Add(Conditional(Clean(l.DockVideoControls), v => v.VideoRedockControlsCommand,
            v => v.AreVideoControlsUndocked, nameof(MainViewModel.AreVideoControlsUndocked)));
        videoItems.Items.Add(Conditional(Clean(l.DockVideo), v => v.VideoDockVideoCommand,
            v => v.IsUndockModeBoth, nameof(MainViewModel.IsUndockModeBoth)));
        videoItems.Items.Add(Conditional(Clean(l.DockWaveform), v => v.VideoDockWaveformCommand,
            v => v.IsUndockModeBoth, nameof(MainViewModel.IsUndockModeBoth)));
        videoItems.Items.Add(Toggle(Clean(l.SelectSubtitleWhilePlaying), v => v.ToggleCurrentSubtitleWhilePlayingCommand,
            v => v.SelectCurrentSubtitleWhilePlaying, nameof(MainViewModel.SelectCurrentSubtitleWhilePlaying)));

        var lVideo = Se.Language.Video;
        var videoMoreList = new List<NativeMenuItem>
        {
            Item(Clean(lVideo.ReEncodeVideoForBetterSubtitlingDotDotDot), v => v.VideoReEncodeCommand),
            Item(Clean(lVideo.CutVideoDotDotDot), v => v.VideoCutCommand),
            Item(Clean(lVideo.BackgroundMusic.GenerateBackgroundMusicDotDotDot), v => v.ShowVideoBackgroundMusicCommand),
            Item(Clean(lVideo.RemoveSwearWords.RemoveSwearWordsDotDotDot), v => v.ShowVideoRemoveSwearWordsCommand),
            Item(Clean(lVideo.TranslateSpeech.TranslateSpeechDotDotDot), v => v.ShowVideoTranslateSpeechCommand),
            Item(Clean(lVideo.RemuxVideoDotDotDot), v => v.ShowVideoRemuxVideoCommand),
            Item(Clean(lVideo.SyncToAudioDotDotDot), v => v.ShowSyncToAudioCommand),

            // Finds who speaks in the video, clones each of them and assigns the cast, so the
            // whole thing can be dubbed in its own voices (#13698).
            Item(Clean(lVideo.TextToSpeech.AutoCastMenuItem), v => v.ShowVideoAutoCastFromVideoCommand),
        };
        videoMoreList.Add(Toggle(Clean(l.WaveformToolbar), v => v.ToggleIsWaveformToolbarVisibleCommand,
            v => v.IsWaveformToolbarVisible, nameof(MainViewModel.IsWaveformToolbarVisible)));

        // Seed with the default header (matches MainViewModel.SetVideoOffsetText's initial value)
        // so the alphabetical sort below places this item with the other "S" entries instead of
        // floating it to the top while the dynamic-header binding waits for Sync(vm) to run.
        var setOffsetItem = new NativeMenuItem(Clean(l.SetVideoOffset));
        setOffsetItem.Click += (_, _) => state.Vm?.ShowVideoSetOffsetCommand.Execute(null);
        state.DynamicHeaders.Add((setOffsetItem, v => Clean(v.SetVideoOffsetText), [nameof(MainViewModel.SetVideoOffsetText)]));
        videoMoreList.Add(setOffsetItem);

        videoMoreList.Add(Toggle(Clean(l.SmpteTiming), v => v.ToggleSmpteTimingCommand,
            v => v.IsSmpteTimingEnabled, nameof(MainViewModel.IsSmpteTimingEnabled)));

        var videoMoreItems = new NativeMenu();
        foreach (var item in videoMoreList.OrderBy(i => i.Header?.TrimStart('_', ' ')))
            videoMoreItems.Items.Add(item);
        var videoMoreMenu = new NativeMenuItem(Clean(Se.Language.General.More)) { Menu = videoMoreItems };
        state.Visibilities.Add((videoMoreMenu, v => v.IsVideoLoaded, [nameof(MainViewModel.IsVideoLoaded)]));
        videoItems.Items.Add(videoMoreMenu);

        // ── Synchronization ───────────────────────────────────────────────────
        var syncItems = new NativeMenu();
        syncItems.Items.Add(Item(Clean(l.AdjustAllTimes), v => v.ShowSyncAdjustAllTimesCommand));
        syncItems.Items.Add(Item(Clean(l.VisualSync), v => v.ShowVisualSyncCommand));
        syncItems.Items.Add(Item(Clean(l.PointSync), v => v.ShowPointSyncCommand));
        syncItems.Items.Add(Item(Clean(l.PointSyncViaOther), v => v.ShowPointSyncViaOtherCommand));
        syncItems.Items.Add(Item(Clean(l.ChangeFrameRate), v => v.ShowSyncChangeFrameRateCommand));
        syncItems.Items.Add(Item(Clean(l.ChangeSpeed), v => v.ShowSyncChangeSpeedCommand));

        // ── Translate ─────────────────────────────────────────────────────────
        var translateItems = new NativeMenu();
        translateItems.Items.Add(Item(Clean(l.AutoTranslate), v => v.ShowAutoTranslateCommand));
        translateItems.Items.Add(Item(Clean(l.TranslateViaCopyPaste), v => v.ShowTranslateViaCopyPasteCommand));

        // ── Options ───────────────────────────────────────────────────────────
        var optionsItems = new NativeMenu();
        optionsItems.Items.Add(Item(Clean(l.Shortcuts), v => v.CommandShowSettingsShortcutsCommand));
        optionsItems.Items.Add(Item(Clean(l.WordLists), v => v.ShowWordListsCommand));
        optionsItems.Items.Add(Item(Clean(l.ChooseLanguage), v => v.CommandShowSettingsLanguageCommand));

        // ── Help ──────────────────────────────────────────────────────────────
        var helpItems = new NativeMenu();
        helpItems.Items.Add(Item($"{Clean(Se.Language.Title)} {Clean(l.HelpTitle)}", v => v.ShowHelpCommand));

        // ── ASSA Tools ────────────────────────────────────────────────────────
        var assaList = new List<NativeMenuItem>
        {
            Item(Clean(l.AssaProgressBar), v => v.ShowAssaGenerateProgressBarCommand),
            Item(Clean(l.AssaChangeResolution), v => v.ShowAssaChangeResolutionCommand),
            Item(Clean(l.AssaGenerateBackground), v => v.ShowAssaGenerateBackgroundCommand),
            Item(Clean(l.AssaImageColorPicker), v => v.ShowAssaImageColorPickerCommand),
            Item(Clean(l.AssaSetPosition), v => v.ShowAssaSetPositionCommand),
            Item(Clean(l.AssaApplyAdvancedEffects), v => v.ShowAssaApplyAdvancedEffectCommand),
            Item(Clean(l.AssaApplyCustomOverrideTags), v => v.ShowAssaApplyCustomOverrideTagsCommand),
            Item(Clean(l.AssaDraw), v => v.ShowAssaDrawCommand),
            Item(Clean(l.AssaFontCollector), v => v.ShowAssaFontCollectorCommand),
            Item(Clean(l.AssaProperties), v => v.ShowAssaPropertiesCommand),
            Item(Clean(l.AssaAttachments), v => v.ShowAssaAttachmentsCommand),
            Item(Clean(l.AssaStyles), v => v.ShowAssaStylesCommand),
        };
        var assaItems = new NativeMenu();
        foreach (var assaItem in assaList.OrderBy(i => i.Header?.Replace("_", string.Empty)))
            assaItems.Items.Add(assaItem);
        assaItems.Items.Add(new NativeMenuItemSeparator());
        assaItems.Items.Add(Item(Clean(l.FilterLayersForDisplayDotDotDot), v => v.ShowPickLayerFilterCommand));
        var assaMenu = new NativeMenuItem(Clean(l.AssaTools)) { Menu = assaItems };
        state.Visibilities.Add((assaMenu, v => v.IsFormatAssa, [nameof(MainViewModel.IsFormatAssa)]));

        // ── SSA Tools ─────────────────────────────────────────────────────────
        // The old .ssa sibling of the ASSA menu: same three dialogs, but the SSA-specific
        // commands, and never visible at the same time (IsFormatSsa vs IsFormatAssa).
        // Kept in InitMenu's order rather than sorted - the headers are the shared Assa*
        // strings, so sorting them here would only diverge from the non-macOS menu.
        var ssaItems = new NativeMenu();
        ssaItems.Items.Add(Item(Clean(l.AssaStyles), v => v.ShowSsaStylesCommand));
        ssaItems.Items.Add(Item(Clean(l.AssaProperties), v => v.ShowSsaPropertiesCommand));
        ssaItems.Items.Add(Item(Clean(l.AssaAttachments), v => v.ShowSsaAttachmentsCommand));
        var ssaMenu = new NativeMenuItem(Clean(l.SsaTools)) { Menu = ssaItems };
        state.Visibilities.Add((ssaMenu, v => v.IsFormatSsa, [nameof(MainViewModel.IsFormatSsa)]));

        // ── Assemble ──────────────────────────────────────────────────────────
        root.Items.Add(new NativeMenuItem(Clean(l.File)) { Menu = fileItems });
        root.Items.Add(new NativeMenuItem(Clean(l.Edit)) { Menu = editItems });
        root.Items.Add(new NativeMenuItem(Clean(l.Tools)) { Menu = toolItems });
        root.Items.Add(state.PluginsItem);
        root.Items.Add(new NativeMenuItem(Clean(l.SpellCheckTitle)) { Menu = spellItems });
        root.Items.Add(new NativeMenuItem(Clean(l.Video)) { Menu = videoItems });
        root.Items.Add(new NativeMenuItem(Clean(l.Synchronization)) { Menu = syncItems });
        root.Items.Add(new NativeMenuItem(Clean(l.Translate)) { Menu = translateItems });
        root.Items.Add(new NativeMenuItem(Clean(l.Options)) { Menu = optionsItems });

        // Window list: one entry per open editor window, checkmark on the active one.
        // Avalonia cannot register an AppKit windows menu (which is what would also feed
        // the Dock icon's window list), so this menu is the discoverable way to switch
        // between the windows File > New window opens.
        state.WindowListItem = new NativeMenuItem(Clean(l.WindowTitle)) { Menu = new NativeMenu() };
        AddStandardWindowItems(state.WindowListItem.Menu, state);
        root.Items.Add(state.WindowListItem);

        root.Items.Add(new NativeMenuItem(Clean(l.HelpTitle)) { Menu = helpItems });
        root.Items.Add(assaMenu);
        root.Items.Add(ssaMenu);

        // Match InitMenu's stable scopes. Localized titles are only for locating the
        // installed AppKit menus, never for storing usage.
        var actions = state.GestureItems.ToDictionary(pair => pair.Item, pair => pair.GetCmd);
        actions[filePropsItem] = v => v.FilePropertiesShowCommand;
        actions[setOffsetItem] = v => v.ShowVideoSetOffsetCommand;

        void Watch(NativeMenu menu, string scope, params string[] path)
        {
            var commands = menu.Items.OfType<NativeMenuItem>().Where(actions.ContainsKey).ToArray();
            foreach (var item in commands)
            {
                var getCommand = actions[item];
                item.Click += (_, _) =>
                {
                    if (Se.Settings.Appearance.HighlightFrequentMenuCommands && state.Vm is { } vm &&
                        FrequentMenuCommands.CommandName(vm, getCommand(vm)) is { } name)
                    {
                        FrequentMenuCommands.Record(scope, name, DateTimeOffset.UtcNow);
                    }
                };
            }

            NativeMenuItem[] previous = [];
            menu.Opening += (_, _) =>
            {
                if (state.Vm is not { } vm || (!Se.Settings.Appearance.HighlightFrequentMenuCommands && previous.Length == 0))
                {
                    return;
                }

                var top = FrequentMenuCommands.Top(scope, commands.Where(i => i.IsVisible && i.IsEnabled),
                    i => FrequentMenuCommands.CommandName(vm, actions[i](vm)), DateTimeOffset.UtcNow).ToArray();
                if (previous.Length > 0 || top.Length > 0)
                {
                    MacWindowsMenuInterop.EmphasizeCommands(path, previous, top);
                    previous = top;
                }
            };
        }

        Watch(fileItems, nameof(l.File), Clean(l.File));
        Watch(importItems, "File/Import", Clean(l.File), Clean(l.Import));
        Watch(exportItems, "File/Export", Clean(l.File), Clean(l.Export));
        Watch(editItems, nameof(l.Edit), Clean(l.Edit));
        Watch(toolItems, nameof(l.Tools), Clean(l.Tools));
        Watch(spellItems, nameof(l.SpellCheckTitle), Clean(l.SpellCheckTitle));
        Watch(videoItems, nameof(l.Video), Clean(l.Video));
        Watch(videoMoreItems, "Video/More", Clean(l.Video), Clean(Se.Language.General.More));
        Watch(syncItems, nameof(l.Synchronization), Clean(l.Synchronization));
        Watch(translateItems, nameof(l.Translate), Clean(l.Translate));
        Watch(optionsItems, nameof(l.Options), Clean(l.Options));
        Watch(helpItems, nameof(l.HelpTitle), Clean(l.HelpTitle));
        Watch(assaItems, nameof(l.AssaTools), Clean(l.AssaTools));
        Watch(ssaItems, nameof(l.SsaTools), Clean(l.SsaTools));

        _building = null;

        UpdateWindowMenus();
    }

    /// <summary>
    // The window state to return to when leaving full screen, per window (weak, so closed windows go away).
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, System.Runtime.CompilerServices.StrongBox<WindowState>> _stateBeforeFullScreen = new();

    /// Minimize / Zoom / Close window, the Window-menu staples AppKit expects every app to
    /// author for itself. Their key equivalents exist only where a menu item carries them, so
    /// without these items ⌘M and ⌘W do nothing at all in SE - there is no fallback for a
    /// missing NSMenuItem.
    /// <para>
    /// Added at build time so they sit above the window list: AppKit appends its own entries
    /// below whatever the menu already holds when <see cref="MacWindowsMenuInterop"/> hands it
    /// over, which is the standard layout. The manual fallback in <see cref="UpdateWindowMenus"/>
    /// clears the whole menu on every refresh, so it re-adds them there too.
    /// </para>
    /// </summary>
    private static void AddStandardWindowItems(NativeMenu menu, MenuState state)
    {
        var l = Se.Language.Main.Menu;

        // Zoom is AppKit's performZoom: - the green button's resize, not full screen.
        // Avalonia's Maximized maps onto that same zoomed state, and toggling matches
        // performZoom:, which returns a zoomed window to its user size.
        menu.Items.Add(WindowActionItem(Clean(l.WindowMinimize), state,
            new KeyGesture(Key.M, KeyModifiers.Meta), w => w.WindowState = WindowState.Minimized));
        menu.Items.Add(WindowActionItem(Clean(l.WindowZoom), state, gesture: null,
            w => w.WindowState = w.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized));

        // Native macOS full screen (its own Space), the green button's default action, with the
        // standard Ctrl+Cmd+F. Leaving goes back to the size the window had before.
        var fullScreenItem = WindowActionItem(FullScreenHeader(state.Window), state,
            new KeyGesture(Key.F, KeyModifiers.Meta | KeyModifiers.Control),
            w =>
            {
                if (w.WindowState == WindowState.FullScreen)
                {
                    w.WindowState = _stateBeforeFullScreen.TryGetValue(w, out var previous) ? previous.Value : WindowState.Normal;
                }
                else
                {
                    _stateBeforeFullScreen.AddOrUpdate(w, new System.Runtime.CompilerServices.StrongBox<WindowState>(w.WindowState));
                    w.WindowState = WindowState.FullScreen;
                }
            });
        menu.Items.Add(fullScreenItem);
        state.FullScreenItem = fullScreenItem;
        menu.Items.Add(new NativeMenuItemSeparator());

        // Keep the label in step with the window ("Exit full screen" while in it, also when
        // the green button or Esc changed the state). Subscribed once per window, since the
        // manual window-menu fallback rebuilds these items on every refresh.
        if (state.Window is { } window && !state.FullScreenHeaderSubscribed)
        {
            state.FullScreenHeaderSubscribed = true;
            window.PropertyChanged += (_, e) =>
            {
                if (e.Property == Window.WindowStateProperty && state.FullScreenItem is { } item)
                {
                    item.Header = FullScreenHeader(window);
                }
            };
        }
    }

    private static string FullScreenHeader(Window? window) =>
        Clean(window?.WindowState == WindowState.FullScreen
            ? Se.Language.General.ExitFullScreen
            : Se.Language.General.FullScreen);

    /// <summary>
    /// A menu item that acts on this menu bar's own window rather than on a view-model command.
    /// macOS shows the focused window's menu bar, so <see cref="MenuState.Window"/> is always the
    /// window the user means.
    /// </summary>
    private static NativeMenuItem WindowActionItem(
        string header, MenuState state, KeyGesture? gesture, Action<Window> action)
    {
        var item = new NativeMenuItem(header);
        if (gesture != null)
        {
            item.Gesture = gesture;
        }

        item.Click += (_, _) =>
        {
            if (state.Window is not { } window)
            {
                return;
            }

            // A modal dialog leaves its owner input-disabled but still showing the menu bar, so
            // an unguarded ⌘W here would close the window out from under the open dialog (#13405
            // is the same "keys land in the main window" trap from the other direction).
            if (WindowService.IsModalDialogOpen)
            {
                return;
            }

            action(window);
        };

        return item;
    }

    // Rebuilds every window's "Window" menu so all menu bars list all open editor
    // windows. Called when a window opens, closes, or is activated (activation also
    // refreshes titles, which change when a file is opened or saved).
    private static void UpdateWindowMenus()
    {
        if (_appKitOwnsWindowsMenu || !_windowsMenuInteropFailed)
        {
            // AppKit populates the menu (and the Dock list) itself, or the first
            // registration attempt has not resolved yet; either way, hands off.
            return;
        }

        foreach (var menuState in _states)
        {
            if (menuState.WindowListItem?.Menu is not NativeMenu menu)
            {
                continue;
            }

            menu.Items.Clear();
            AddStandardWindowItems(menu, menuState);
            foreach (var other in _states)
            {
                var window = other.Window;
                if (window == null)
                {
                    continue;
                }

                var title = string.IsNullOrWhiteSpace(window.Title) ? "Subtitle Edit" : window.Title;
                var item = new NativeMenuItem(Literal(title))
                {
                    ToggleType = MenuItemToggleType.CheckBox,
                    IsChecked = ReferenceEquals(other, _active),
                };
                var captured = window;
                item.Click += (_, _) => captured.Activate();
                menu.Items.Add(item);
            }
        }
    }

    // Called from LoadLanguage to rebuild all menu strings after a language switch.
    public static void Rebuild(MainViewModel vm)
    {
        var state = StateFor(vm);
        if (state?.Root == null || state.Window == null)
        {
            return;
        }
        state.Root.Items.Clear();
        MakeStructure(state.Root, state.Window);
        NativeMenu.SetMenu(state.Window, state.Root);
        if (Application.Current != null)
        {
            SetupAppMenu(Application.Current);
        }
        Sync(vm);
    }

    // ── Phase 2 ──────────────────────────────────────────────────────────────
    // Called from MainViewModel.OnLoaded. Applies initial states, gestures,
    // PropertyChanged subscriptions, and dynamic submenus.

    public static void Sync(MainViewModel vm)
    {
        // Bind this VM to its own window's menu: the state already holding the VM (re-sync),
        // else the state for the VM's window, else the newest still-unbound one.
        var state = _states.FirstOrDefault(s => ReferenceEquals(s.Vm, vm))
                    ?? _states.FirstOrDefault(s => ReferenceEquals(s.Window, vm.Window))
                    ?? _states.LastOrDefault(s => s.Vm == null);
        if (state == null)
        {
            return;
        }

        if (state.Handler != null && state.Vm != null)
        {
            state.Vm.PropertyChanged -= state.Handler;
        }

        state.Vm = vm;

        vm.NativeMenuReopen = state.ReopenItem;
        vm.NativeMenuRecentVideos = state.RecentVideosItem;
        vm.NativeMenuPlugins = state.PluginsItem;
        vm.NativeMenuAudioTracks = state.AudioTracksItem;

        var shortcuts = ShortcutsMain.GetUsedShortcuts(vm);
        foreach (var (getCmd, item) in state.GestureItems)
            item.Gesture = FindGesture(getCmd(vm), shortcuts);

        foreach (var (item, isVisible, _) in state.Visibilities)
            item.IsVisible = isVisible(vm);

        foreach (var (item, isChecked, _) in state.Toggles)
            item.IsChecked = isChecked(vm);

        foreach (var (item, getHeader, _) in state.DynamicHeaders)
            item.Header = getHeader(vm);

        UpdatePluginsMenuVisibility(vm);

        state.Handler = (s, e) =>
        {
            if (s is not MainViewModel v2 || e.PropertyName is null)
            {
                return;
            }
            foreach (var (item, isVisible, props) in state.Visibilities)
                if (props.Contains(e.PropertyName))
                {
                    item.IsVisible = isVisible(v2);
                }
            foreach (var (item, isChecked, props) in state.Toggles)
                if (props.Contains(e.PropertyName))
                {
                    item.IsChecked = isChecked(v2);
                }
            foreach (var (item, getHeader, props) in state.DynamicHeaders)
                if (props.Contains(e.PropertyName))
                {
                    item.Header = getHeader(v2);
                }
        };
        vm.PropertyChanged += state.Handler;

        UpdateRecentFiles(vm);
        UpdateRecentVideos(vm);
        UpdatePluginsMenu(vm);
    }

    // ── Dynamic submenu updaters ──────────────────────────────────────────────

    private static void PopulateRecentNativeMenu<T>(
        NativeMenuItem? parentItem,
        IReadOnlyList<T> items,
        Func<T, (string Header, Action ClickAction)> itemFactory,
        string clearHeader,
        Action clearAction)
    {
        if (parentItem?.Menu is not NativeMenu menu)
        {
            return;
        }

        menu.Items.Clear();
        parentItem.IsEnabled = items.Count > 0;

        if (items.Count == 0)
        {
            return;
        }

        foreach (var item in items)
        {
            var (header, clickAction) = itemFactory(item);
            if (header.Length > 80)
            {
                header = "…" + header[^77..];
            }

            var recentItem = new NativeMenuItem(Literal(header));
            recentItem.Click += (_, _) => clickAction();
            menu.Items.Add(recentItem);
        }

        menu.Items.Add(new NativeMenuItemSeparator());
        var clearItem = new NativeMenuItem(Clean(clearHeader));
        clearItem.Click += (_, _) => clearAction();
        menu.Items.Add(clearItem);
    }

    public static void UpdateRecentFiles(MainViewModel vm)
    {
        var files = Se.Settings.File.RecentFiles
            .Where(p => Se.Settings.File.ShowRecentFiles && !string.IsNullOrEmpty(p.SubtitleFileName) && System.IO.File.Exists(p.SubtitleFileName))
            .ToList();

        PopulateRecentNativeMenu(
            vm.NativeMenuReopen,
            files,
            file =>
            {
                var header = file.SubtitleFileName ?? string.Empty;
                if (!string.IsNullOrEmpty(file.SubtitleFileNameOriginal) && System.IO.File.Exists(file.SubtitleFileNameOriginal))
                {
                    header += " + ";
                    header += System.IO.Path.GetDirectoryName(file.SubtitleFileName) == System.IO.Path.GetDirectoryName(file.SubtitleFileNameOriginal)
                        ? System.IO.Path.GetFileName(file.SubtitleFileNameOriginal)
                        : file.SubtitleFileNameOriginal;
                }
                var captured = file;
                return (header, () => vm.CommandFileReopenCommand.Execute(captured));
            },
            Se.Language.Main.Menu.ClearRecentFiles,
            () => vm.CommandFileClearRecentFilesCommand.Execute(null));
    }

    public static void UpdateRecentVideos(MainViewModel vm)
    {
        var files = Se.Settings.Video.RecentFiles
            .Where(f => Se.Settings.File.ShowRecentFiles && !string.IsNullOrWhiteSpace(f))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        PopulateRecentNativeMenu(
            vm.NativeMenuRecentVideos,
            files,
            file =>
            {
                var captured = file;
                return (captured, () => vm.CommandVideoReopenCommand.Execute(captured));
            },
            Se.Language.Video.ClearRecentVideos,
            () => vm.CommandVideoClearRecentFilesCommand.Execute(null));
    }

    /// <summary>
    /// Show/hide the top-level Plugins menu from the "Show Plugins menu" setting. Must be
    /// IsVisible, not IsEnabled: macOS ignores the enabled state of a top-level title that
    /// carries a submenu, so a disabled item stayed on the menu bar (issue #14524).
    /// </summary>
    public static void UpdatePluginsMenuVisibility(MainViewModel vm)
    {
        if (vm.NativeMenuPlugins != null)
        {
            vm.NativeMenuPlugins.IsVisible = Se.Settings.Appearance.ShowPluginsMenu;
        }
    }

    public static void UpdatePluginsMenu(MainViewModel vm)
    {
        if (vm.NativeMenuPlugins?.Menu is not NativeMenu menu)
        {
            return;
        }

        menu.Items.Clear();

        var enabled = vm.PluginShortcutEntries;

        if (enabled.Count == 0)
        {
            menu.Items.Add(new NativeMenuItem(Se.Language.Plugins.NoPluginsInstalled) { IsEnabled = false });
        }
        else
        {
            var shortcuts = ShortcutsMain.GetUsedShortcuts(vm);
            foreach (var entry in enabled)
            {
                var pluginItem = new NativeMenuItem(Literal(entry.Plugin.DisplayName))
                {
                    IsEnabled = entry.Plugin.CanRun,
                    Gesture = FindGesture(entry.Command, shortcuts),
                };
                var captured = entry.Command;
                pluginItem.Click += (_, _) => captured.Execute(null);
                menu.Items.Add(pluginItem);
            }
        }

        menu.Items.Add(new NativeMenuItemSeparator());
        var manageItem = new NativeMenuItem(Se.Language.Plugins.ManagePlugins);
        manageItem.Click += (_, _) => vm.ShowPluginManagerCommand.Execute(null);
        menu.Items.Add(manageItem);
    }

    public static void UpdateAudioTracksMenu(MainViewModel vm, IList<AudioTrackInfo> tracks, AudioTrackInfo? current)
    {
        if (vm.NativeMenuAudioTracks?.Menu is not NativeMenu menu)
        {
            return;
        }

        menu.Items.Clear();

        foreach (var track in tracks)
        {
            var trackName = string.Format(Se.Language.Main.AudioTrackX, track.Id);
            if (!string.IsNullOrEmpty(track.Language))
            {
                var lang = Iso639Dash2LanguageCode.List.FirstOrDefault(p => p.ThreeLetterCode == track.Language);
                trackName += string.IsNullOrEmpty(lang?.EnglishName) ? $" - {track.Language}" : $" - {lang.EnglishName}";
            }
            if (!string.IsNullOrEmpty(track.Title))
            {
                trackName += $" - {track.Title}";
            }

            var item = new NativeMenuItem(Literal(trackName));
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.IsChecked = track.FfIndex == (current?.FfIndex ?? -1);
            var captured = track;
            item.Click += (_, _) => vm.PickAudioTrackCommand.Execute(captured);
            menu.Items.Add(item);
        }
    }

    public static void UpdateShortcuts(MainViewModel vm)
    {
        var state = StateFor(vm);
        if (state == null)
        {
            return;
        }

        var shortcuts = ShortcutsMain.GetUsedShortcuts(vm);
        foreach (var (getCmd, item) in state.GestureItems)
            item.Gesture = FindGesture(getCmd(vm), shortcuts);

        // Plugin items are rebuilt rather than tracked in GestureItems, so refresh
        // them here too for the Shortcuts window to update their gestures.
        UpdatePluginsMenu(vm);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static MenuState? StateFor(MainViewModel vm) =>
        _states.FirstOrDefault(s => ReferenceEquals(s.Vm, vm))
        ?? _states.FirstOrDefault(s => ReferenceEquals(s.Window, vm.Window));

    // The VM the app menu (About, Preferences: app-global, not per window) targets:
    // the most recently activated window's, falling back to any bound one.
    private static MainViewModel? GetVm() =>
        _active?.Vm ?? _states.Select(s => s.Vm).FirstOrDefault(v => v != null);

    private static NativeMenuItem Item(string? header, Func<MainViewModel, IRelayCommand> getCmd)
    {
        var state = _building!;
        var item = new NativeMenuItem(header ?? string.Empty);
        item.Click += (_, _) => { var v = state.Vm; if (v != null)
        {
            getCmd(v).Execute(null);
        } };
        state.GestureItems.Add((getCmd, item));
        return item;
    }

    private static NativeMenuItem Conditional(string? header, Func<MainViewModel, IRelayCommand> getCmd,
        Func<MainViewModel, bool> isVisible, params string[] propertyNames)
    {
        var item = Item(header, getCmd);
        _building!.Visibilities.Add((item, isVisible, propertyNames));
        return item;
    }

    private static NativeMenuItem Toggle(string? header, Func<MainViewModel, IRelayCommand> getCmd,
        Func<MainViewModel, bool> isChecked, params string[] propertyNames)
    {
        var state = _building!;
        var item = new NativeMenuItem(header ?? string.Empty);
        item.ToggleType = MenuItemToggleType.CheckBox;
        item.Click += (_, _) => { var v = state.Vm; if (v != null)
        {
            getCmd(v).Execute(null);
        } };
        state.Toggles.Add((item, isChecked, propertyNames));
        state.GestureItems.Add((getCmd, item));
        return item;
    }

    private static KeyGesture? FindGesture(IRelayCommand command, List<ShortCut> shortcuts)
    {
        foreach (var sc in shortcuts)
        {
            if (ReferenceEquals(sc.Action, command))
            {
                return InitMenu.ToKeyGesture(sc);
            }
        }
        return null;
    }

    private static bool _dockMenuInstalled;

    /// <summary>
    /// Adds a "New window" command to the Dock icon's context menu (like Finder's
    /// "New Finder Window") via Avalonia's NativeDock attached property. AppKit
    /// shows it above the standard Dock items (the window list, Options, Quit).
    /// </summary>
    private static void InstallDockMenu()
    {
        if (_dockMenuInstalled || Avalonia.Application.Current is not { } app)
        {
            return;
        }

        var newWindowItem = new NativeMenuItem(Clean(Se.Language.Main.Menu.NewWindow));
        newWindowItem.Click += (_, _) => MainWindowFactory.OpenNewWindow();
        var dockMenu = new NativeMenu();
        dockMenu.Add(newWindowItem);
        NativeDock.SetMenu(app, dockMenu);
        _dockMenuInstalled = true;
    }

    private static string Clean(string? s) => s?.Replace("_", string.Empty) ?? string.Empty;

    /// <summary>
    /// For text that is not ours (file names, window titles, track and plugin names): Avalonia
    /// strips the first "_" from a native menu title as an access-key marker, so
    /// "my_file_name.srt" shows as "myfile_name.srt". Doubling each one keeps them all.
    /// </summary>
    private static string Literal(string? s) => s?.Replace("_", "__") ?? string.Empty;
}
