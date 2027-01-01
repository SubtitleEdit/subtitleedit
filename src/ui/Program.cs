using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent2;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.MainHelpers;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Compression;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Initializers;
using Optris.Icons.Avalonia;
using Optris.Icons.Avalonia.FontAwesome;
using Optris.Icons.Avalonia.MaterialDesign;
using SkiaSharp;
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace Nikse.SubtitleEdit
{
    internal partial class Program
    {
        private const string AppName = "Subtitle Edit";

        internal static bool IsWayland { get; private set; }

        public static string? PendingFileToOpen { get; set; }
        public static string? PendingVideoToOpen { get; set; }
        public static bool FileOpenedViaActivation { get; set; }

        // Set once the first editor window has made its startup file decision - after the
        // activation grace delay in MainViewModel.OnLoaded. Until then a macOS File
        // activation belongs to that window (routed via PendingFileToOpen); afterwards it
        // means "opened while running" and gets a window of its own. lifetime.MainWindow
        // cannot serve as this test: it is assigned before Start() pumps the run loop that
        // delivers activations, so it is already non-null when a cold-launch Finder
        // double-click's activation arrives - which used to send the file to a second
        // window while the primary one started up empty.
        public static bool StartupFileDecisionDone { get; set; }

        // Distinguishes a genuine double-click on the Dock icon from the single-click
        // activation AppKit sends on every Dock click - see the Reopen handling below.
        private static long _lastReopenActivationTicks = long.MinValue / 2;
        private const long DoubleClickIntervalMs = 500;

        [STAThread]
        public static void Main(string[] args)
        {
            // Must run before any SkiaSharp.HarfBuzz use so the bundled libHarfBuzzSharp
            // deep-binds its own hb_* symbols and doesn't crash the export shaper on Linux (#11864).
            Nikse.SubtitleEdit.UiLogic.HarfBuzzNativeFix.Apply();

            // Must run before Avalonia creates Skia's font manager, which spins forever on a
            // font without a family name - no window, no error log (Ubuntu 26.04 user report).
            FontconfigFamilyGuard.Apply();

            // Must run before Avalonia starts NSApplication, which is when AppKit builds its menus.
            Nikse.SubtitleEdit.Features.Main.Layout.MacFullScreenMenuInterop.DisableAutomaticFullScreenMenuItem();

            // Child processes inherit the error mode, so a crashing Whisper engine/ffmpeg exits
            // instead of hanging on a Windows "has stopped working" dialog (stalling batch jobs).
            if (OperatingSystem.IsWindows())
            {
                SetErrorMode(0x0001 | 0x0002); // SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX
            }

            try
            {
                // Global exception handling
                AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
                {
                    var exception = e.ExceptionObject as Exception;
                    Se.LogError(exception ?? new Exception(), "Unhandled AppDomain Exception");
                };

                // UI-thread exception handling. Avalonia routes exceptions thrown from
                // command/event handlers (e.g. a key binding) here, not through
                // AppDomain.UnhandledException - so without this they could crash the app
                // with nothing written to error-log.txt (see issue #11515). Log it and mark
                // it handled so the app stays alive and the user gets a stack trace.
                Dispatcher.UIThread.UnhandledException += (sender, e) =>
                {
                    Se.LogError(e.Exception, "Unhandled UI thread exception");
                    e.Handled = true;
                };

                // Setup application lifetime
                var lifetime = new ClassicDesktopStyleApplicationLifetime
                {
                    Args = args,
                    // macOS apps keep running when their last window closes (see
                    // MainWindowFactory.QuitRequested); elsewhere closing it quits.
                    ShutdownMode = OperatingSystem.IsMacOS() ? ShutdownMode.OnExplicitShutdown : ShutdownMode.OnLastWindowClose
                };

                // Cmd+Q, Quit in the Dock menu, logout: the user wants the app gone, so closing
                // the last window must exit even on macOS (see MainWindowFactory.QuitRequested).
                lifetime.ShutdownRequested += (_, _) =>
                    Nikse.SubtitleEdit.Features.Main.Layout.MainWindowFactory.QuitRequested = true;

                // Register icon providers
                IconProvider.Current
                    .Register<FontAwesomeIconProvider>()
                    .Register<MaterialDesignIconProvider>();

                // Load settings. A missing settings file means this is the first start.
                _isFirstRun = !System.IO.File.Exists(Se.GetSettingsFilePath());
                Se.LoadSettings();

                // Must precede the format warm-up below: the CHK format's constructor resolves
                // code page 850, which throws NotSupportedException without this provider.
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

                // Building the subtitle-format list loads and JIT-compiles ~330 types, which cost
                // ~40-90 ms on the UI thread inside the MainViewModel constructor. Start it now on
                // a worker thread so it runs alongside the dependency-injection build and Avalonia's
                // XAML parsing below; by the time the view model asks for the list it is usually
                // already there, and if it isn't the caller just waits as long as it used to.
                Nikse.SubtitleEdit.Core.SubtitleFormats.SubtitleFormat.WarmUpAsync();

                // Wire the shared spell-check / OCR-fix engine (libuilogic) to the live UI settings so
                // it reads the same values without depending on the UI's Se config type (#11744).
                SpellCheckConfig.DictionariesFolder = () => Se.DictionariesFolder;
                SpellCheckConfig.UseWordSplitList = () => Se.Settings.Ocr.UseWordSplitList;
                SpellCheckConfig.TreatInApostropheAsIng = () => Se.Settings.Tools.SpellCheckEnglishTreatInApostropheAsIng;
                SpellCheckConfig.LogError = msg => Se.LogError(msg);

                // Load the UI translation before any window or the macOS native menu bar is built,
                // so the menu bar isn't constructed with the default English strings (issue #11505).
                Se.LoadLanguage();

                // Build and configure the app
                var appBuilder = AppBuilder.Configure<Application>()
                    .UsePlatformDetect();

                // Register the embedded Inter font ONLY on Linux, as the last-resort default. Avalonia v12's
                // font manager throws "Could not create glyphTypeface. Font family: $Default" at startup
                // when Skia reports no usable default family - minimal installs without
                // fontconfig-discoverable fonts (e.g. Debian 13 trixie base — issue #11355), or a locale
                // default font Skia drops (#15786). Forcing Inter as the default on macOS and
                // Windows, however, overrides the system font and its CJK fallback, so Korean/Japanese/
                // Chinese UI text renders as boxes (Inter has no CJK glyphs). Windows always has system
                // fonts with proper fallback, so it uses the system default; macOS is handled below - a
                // fixed default font works around an Avalonia caret-positioning bug with the hidden
                // system font, while keeping CJK fallback.
                if (OperatingSystem.IsLinux())
                {
                    if (Se.Settings.General.LinuxUseWayland == true)
                    {
                        // Track the backend that starts, since XWayland sessions can expose both displays.
                        var initializeX11 = appBuilder.WindowingSubsystemInitializer!;
                        IsWayland = true;
                        appBuilder.UseWindowingSubsystem(() =>
                        {
                            IsWayland = false;
                            ApplyLinuxDeadKeyInputFix();
                            initializeX11();
                        }).UseWaylandWithFallback();
                    }
                    else
                    {
                        ApplyLinuxDeadKeyInputFix();
                    }

                    // The system default font is kept when Skia reports one; otherwise
                    // GetLinuxDefaultFontFamilyOverride picks fontconfig's font or Inter. Inter has no
                    // CJK glyphs and Avalonia does not fall back to system fonts from a forced embedded
                    // default - so name the common Linux CJK families explicitly. fontconfig resolves whichever of these is installed
                    // (normal desktops ship Noto Sans CJK); minimal installs have no CJK font at all,
                    // so CJK can't render there regardless. The non-CJK-suffixed Noto families and the
                    // Nanum/WenQuanYi entries cover distros that ship a region-specific Korean/Chinese
                    // font instead of the full Noto Sans CJK pack.
                    appBuilder = appBuilder
                        .WithInterFont()
                        .With(new FontManagerOptions
                        {
                            DefaultFamilyName = GetLinuxDefaultFontFamilyOverride(),
                            FontFallbacks = new[]
                            {
                                new FontFallback { FontFamily = new FontFamily("Noto Sans CJK SC") },
                                new FontFallback { FontFamily = new FontFamily("Noto Sans CJK KR") },
                                new FontFallback { FontFamily = new FontFamily("Noto Sans CJK JP") },
                                new FontFallback { FontFamily = new FontFamily("Noto Sans CJK TC") },
                                new FontFallback { FontFamily = new FontFamily("Noto Sans KR") },
                                new FontFallback { FontFamily = new FontFamily("Noto Sans JP") },
                                new FontFallback { FontFamily = new FontFamily("Noto Sans SC") },
                                new FontFallback { FontFamily = new FontFamily("NanumGothic") },
                                new FontFallback { FontFamily = new FontFamily("Nanum Gothic") },
                                new FontFallback { FontFamily = new FontFamily("UnDotum") },
                                new FontFallback { FontFamily = new FontFamily("WenQuanYi Zen Hei") },
                                new FontFallback { FontFamily = new FontFamily("WenQuanYi Micro Hei") },
                            }
                        });
                }
                else if (OperatingSystem.IsMacOS())
                {
                    // macOS exposes its default UI font (San Francisco) only as the private family
                    // ".AppleSystemUIFont", and Avalonia mis-positions the caret / selection edge with it:
                    // it places the caret at each glyph's advance width and ignores ink that overruns the
                    // advance box (e.g. the ellipsis), so the caret lands inside the rendered glyph. Use a
                    // real, always-present font (Helvetica Neue) as the default instead - it has no such
                    // overhang - and name the macOS CJK families explicitly so Korean/Japanese/Chinese still
                    // render (Helvetica Neue has no CJK glyphs). (#12009 follow-up)
                    appBuilder = appBuilder
                        .With(new FontManagerOptions
                        {
                            DefaultFamilyName = "Helvetica Neue",
                            FontFallbacks = new[]
                            {
                                new FontFallback { FontFamily = new FontFamily("PingFang SC") },
                                new FontFallback { FontFamily = new FontFamily("PingFang TC") },
                                new FontFallback { FontFamily = new FontFamily("Hiragino Sans") },
                                new FontFallback { FontFamily = new FontFamily("Apple SD Gothic Neo") },
                            }
                        });
                }
                else if (OperatingSystem.IsWindows())
                {
                    // Windows was the only platform left without an explicit fallback chain, so a
                    // glyph the current font lacks had to be resolved by Skia/DirectWrite alone -
                    // which does not always answer for a run that also carries a style variant. That
                    // is how italic Arabic in the subtitle grid ("Show formatting" renders {\i1} as
                    // a real italic run) came out as empty boxes while the same line was fine in the
                    // text box, waveform and video (issue #14150). Naming the families explicitly
                    // makes Avalonia resolve the missing glyph itself, before it ever gets there.
                    // Segoe UI covers Latin/Greek/Cyrillic/Arabic/Hebrew/Thai; the rest fill in the
                    // scripts it has no glyphs for. A fallback is only consulted for a character the
                    // requested font cannot render, so this adds candidates without changing any text
                    // that already renders.
                    appBuilder = appBuilder
                        .With(new FontManagerOptions
                        {
                            FontFallbacks = new[]
                            {
                                new FontFallback { FontFamily = new FontFamily("Segoe UI") },
                                new FontFallback { FontFamily = new FontFamily("Tahoma") },
                                new FontFallback { FontFamily = new FontFamily("Arial") },
                                new FontFallback { FontFamily = new FontFamily("Nirmala UI") },
                                new FontFallback { FontFamily = new FontFamily("Microsoft YaHei") },
                                new FontFallback { FontFamily = new FontFamily("Microsoft JhengHei") },
                                new FontFallback { FontFamily = new FontFamily("Yu Gothic UI") },
                                new FontFallback { FontFamily = new FontFamily("Malgun Gothic") },
                                new FontFallback { FontFamily = new FontFamily("Segoe UI Emoji") },
                            }
                        });

                    // Opt-in alternatives to Avalonia's default composition, for GPU/driver setups
                    // where the desktop flickers through SE's windows during heavy redraws (#15848).
                    var win32Options = MakeWin32PlatformOptions();
                    if (win32Options != null)
                    {
                        appBuilder = appBuilder.With(win32Options);
                    }
                }

                appBuilder = appBuilder
                    .With(new X11PlatformOptions
                    {
                        RenderingMode = new[] { X11RenderingMode.Glx, X11RenderingMode.Egl },

                        // Required for dead-key composition on Linux: without it Avalonia opens
                        // neither an input method nor XIM for European locales, so dead keys type
                        // nothing (issues #13333, #12334, #10618). Which input path is then used is
                        // steered by ApplyLinuxDeadKeyInputFix above: non-CJK locales get XIM with
                        // libX11's local compose (reliable), CJK locales keep the ibus/fcitx D-Bus
                        // route. Users can still opt out with AVALONIA_IM_MODULE=none.
                        EnableIme = true,
                    })
                    .With(new MacOSPlatformOptions
                    {
                        // Avalonia's own Services/Hide/Quit app-menu items are English only;
                        // InitNativeMacMenu.SetupAppMenu adds translated ones instead.
                        DisableDefaultApplicationMenuItems = true,
                    })
                    .With(new AvaloniaNativePlatformOptions
                    {
                        // The macOS default renders mpv into IOSurfaces and needs the Metal compositor.
                        // Switching between Metal and OpenGL requires a restart.
                        RenderingMode = Se.Settings.Video.VideoPlayer.Equals(VideoPlayerName.MpvMetal, StringComparison.OrdinalIgnoreCase)
                            ?
                            [
                                AvaloniaNativeRenderingMode.Metal,
                                AvaloniaNativeRenderingMode.OpenGl,
                                AvaloniaNativeRenderingMode.Software
                            ]
                            :
                            [
                                AvaloniaNativeRenderingMode.OpenGl,
                                AvaloniaNativeRenderingMode.Metal,
                                AvaloniaNativeRenderingMode.Software
                            ]
                    })
                    .AfterSetup(b => ConfigureApplication(b, lifetime))
                    .SetupWithLifetime(lifetime);

                // Avalonia's OpenGL errors went nowhere - a player that never got a picture left
                // no trace of why in the error log.
                AvaloniaOpenGlLogSink.Install();

                // Configure dependency injection
                SetupDependencyInjection();

                // Set current theme
                UiTheme.SetCurrentTheme();

                // Type-to-search in all drop-downs (e.g. typing "Ar" selects "Arial")
                UiUtil.EnableComboBoxTypeSearch();

                // Setup main window (Batch Convert standalone if requested via CLI)
                if (HasBatchConvertUiArg(args))
                {
                    // No editor window will run OnLoaded to consume PendingFileToOpen, so
                    // route any macOS File activation straight to a new editor window.
                    StartupFileDecisionDone = true;

                    SetupBatchConvertOnlyWindow(lifetime);

                    // Force-terminate the process once the window closes. Under
                    // ShutdownMode.OnLastWindowClose a single stray window is enough to keep the
                    // app alive as an invisible background process - e.g. a leaked non-taskbar
                    // "please wait" progress window or an undocked video/audio window. Such a
                    // lingering process holds file/current-directory handles and locks the folder
                    // it was working in, which the user then can't delete or move (#12172).
                    // Editor windows get the same guarantee (counted across all windows, so
                    // File > New window works) inside MainWindowFactory.
                    if (lifetime.MainWindow != null)
                    {
                        lifetime.MainWindow.Closed += (_, _) => Environment.Exit(0);
                    }
                }
                else
                {
                    // Window creation (content, scale, macOS menu bar, close-to-exit hook) lives
                    // in MainWindowFactory, shared with File > New window's extra editor windows.
                    SetupMainWindow(lifetime);
                }

#if DEBUG
                Application.Current?.AttachDeveloperTools();
#endif

                // Start the application
                var exitCode = lifetime.Start(args);

                // macOS: Quit with no editor window open ends the lifetime here; exit the same
                // hard way closing the last window does, so no stray thread keeps the process.
                if (OperatingSystem.IsMacOS())
                {
                    Environment.Exit(exitCode);
                }
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "Critical error during application startup");
                Environment.Exit(1);
            }
        }

        [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
        private static partial int setenv(string name, string value, int overwrite);

        [LibraryImport("kernel32.dll")]
        private static partial uint SetErrorMode(uint mode);

        /// <summary>
        /// Returns a default font family for Avalonia when Skia has none, or null when Skia's own
        /// default is usable. Skia's fontconfig matcher (still in SkiaSharp 3.119) only accepts
        /// fontconfig's default font if its family is among the first 16 names of the substituted
        /// pattern. On e.g. zh_CN the default is a CJK font that wins on language but sits far
        /// down the sans-serif list, so Skia drops it and reports an empty default family.
        /// Avalonia then falls back to the alphabetically first system font - often an X11 bitmap
        /// font it cannot load - and startup dies with "Could not create glyphTypeface. Font
        /// family: $Default". Character matching has no such limit, so it recovers the font
        /// fontconfig really picked; the embedded Inter font covers systems where even that
        /// yields nothing usable.
        /// </summary>
        private static string? GetLinuxDefaultFontFamilyOverride()
        {
            if (!string.IsNullOrEmpty(SKTypeface.Default.FamilyName))
            {
                return null;
            }

            using var typeface = SKFontManager.Default.MatchCharacter('a');
            if (typeface == null || typeface.TableCount == 0 || string.IsNullOrEmpty(typeface.FamilyName))
            {
                return "fonts:Inter#Inter"; // no tables = bitmap font (PCF/BDF), which Avalonia cannot load
            }

            return typeface.FamilyName;
        }

        /// <summary>
        /// Makes dead-key accents (á, ê, õ, ...) work on Linux. Avalonia's ibus D-Bus client
        /// (enabled via EnableIme below) races key events against ibus and loses: the dead key
        /// and the following letter are both swallowed before they reach the app, so no app-level
        /// fallback can recover them (issues #13333, #12334, #10618; verified against a
        /// Xvfb + ibus test rig - see PR). Instead, for non-CJK locales, steer Avalonia to XIM
        /// with libX11's built-in "local" input method, which composes dead keys client-side and
        /// needs no input-method daemon at all. CJK locales are left untouched so Chinese/
        /// Japanese/Korean input keeps the ibus/fcitx D-Bus route. fcitx is never overridden
        /// (the race is ibus-specific, and fcitx users need it for e.g. Vietnamese - #17468),
        /// and setting AVALONIA_IM_MODULE to anything skips this entirely.
        /// </summary>
        private static void ApplyLinuxDeadKeyInputFix()
        {
            if (!OperatingSystem.IsLinux())
            {
                return;
            }

            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AVALONIA_IM_MODULE")))
            {
                return; // explicit user choice wins
            }

            var lang = Environment.GetEnvironmentVariable("LANG") ?? string.Empty;
            if (lang.Contains("zh") || lang.Contains("ja") || lang.Contains("ko"))
            {
                return; // keep the real input method for CJK text entry
            }

            if (IsFcitxConfigured())
            {
                // The dead-key race is in Avalonia's ibus client; fcitx users chose a real input
                // method (e.g. Vietnamese Telex via fcitx5-lotus) regardless of locale (#17468).
                return;
            }

            // Avalonia picks its input path from the managed environment: clearing the IM-module
            // variables makes its D-Bus IME detection fall through, and "@im=local" makes its
            // ShouldUseXim check pass. libX11 reads XMODIFIERS through native getenv when XOpenIM
            // runs, and managed SetEnvironmentVariable never reaches the native environment, so
            // the value must also be set via libc setenv - before Avalonia loads libX11.
            Environment.SetEnvironmentVariable("GTK_IM_MODULE", null);
            Environment.SetEnvironmentVariable("QT_IM_MODULE", null);
            Environment.SetEnvironmentVariable("XMODIFIERS", "@im=local");
            setenv("XMODIFIERS", "@im=local", 1);
        }

        /// <summary>
        /// True when the desktop session points GTK/Qt/XIM clients at fcitx (fcitx4 or fcitx5).
        /// </summary>
        private static bool IsFcitxConfigured()
        {
            foreach (var name in new[] { "GTK_IM_MODULE", "QT_IM_MODULE", "XMODIFIERS" })
            {
                var value = Environment.GetEnvironmentVariable(name);
                if (value != null && value.Contains("fcitx", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static void ConfigureApplication(AppBuilder b, ClassicDesktopStyleApplicationLifetime lifetime)
        {
            // First start: prefer the installer language, then the system language, then
            // English. Runs here - once Avalonia's platform is up, so the translations can be
            // unpacked from the embedded asset - and before the app menu and the main window's
            // native menu bar are built, since both read the loaded translation once.
            if (_isFirstRun)
            {
                ApplyFirstRunLanguage();
            }

            // Setup Fluent 2 theme
            UiTheme.FluentTheme = UiTheme.CreateFluentTheme();
            UiTheme.FluentTheme.Palettes.Add(ThemeVariant.Dark, new ColorPaletteResources()
            {
                RegionColor = UiUtil.GetDarkThemeBackgroundColor(),
            });

            if (b.Instance != null)
            {
                b.Instance.Styles.Add(UiTheme.FluentTheme);
                UiUtil.ApplyFluent2TableViewTheme(b.Instance);

                // Apply app-level style overrides
                b.Instance.Styles.Add(new StyleInclude(new Uri("avares://SubtitleEdit/Styles.axaml", UriKind.Absolute))
                {
                    Source = new Uri("avares://SubtitleEdit/Styles.axaml")
                });

                // The Fluent theme makes every GridSplitter focusable (keyboard resize), so screen
                // readers land on each splitter while tabbing; without a name they are announced as
                // a bare generic Avalonia control. One app-level style names them all (#12087).
                b.Instance.Styles.Add(new Style(x => x.OfType<GridSplitter>())
                {
                    Setters = { new Setter(AutomationProperties.NameProperty, Se.Language.General.ResizePanels) },
                });

                // NumericUpDown's inner text box is what actually holds keyboard focus. Screen
                // readers deliberately stay quiet when a plain edit control's value changes (the
                // caret events cover it in a real text field), so Up/Down stepping is inaudible;
                // announced as a spinner, every value change is spoken (#12087).
                b.Instance.Styles.Add(new Style(x => x.OfType<NumericUpDown>().Descendant().OfType<TextBox>())
                {
                    Setters = { new Setter(AutomationProperties.ControlTypeOverrideProperty, AutomationControlType.Spinner) },
                });

                // Make combo box / spinner value changes audible to screen readers (#12087).
                ScreenReaderAnnouncements.Initialize();

                // Name the focused text box inside spinners, autocomplete and editable combo boxes.
                AccessibleLabels.RegisterInnerTextBoxNames();

                // Set application name
                b.Instance.Name = AppName;

                // Setup native menu
                SetupNativeMenu(b.Instance, lifetime);

                // Register Alt+Space handler for all windows (Windows-only)
                UiUtil.RegisterWindowsSystemMenuClassHandler();
            }

            // Apply scrollbar visibility based on OS preference
            UiTheme.ApplyScrollBarStyle();

            // Prevent scrollbar double-tap from triggering ListBox/TableView actions globally
            ListBox.DoubleTappedEvent.AddClassHandler<ListBox>((_, e) =>
            {
                if (UiUtil.IsScrollBarSource(e))
                {
                    e.Handled = true;
                }
            });

            // Keep the selection on a macOS Ctrl+click on a selected row of any list
            MacContextClickSelection.Register();

            // Set custom font
            if (Application.Current != null && !string.IsNullOrEmpty(Se.Settings.Appearance.FontName))
            {
                UiUtil.SetFontName(Se.Settings.Appearance.FontName);
            }

            // Suppress tooltips on windows that are not active. By default
            // Avalonia opens tooltips on hover regardless of whether the owning
            // window is foregrounded — on macOS this lets toolbar hints from
            // SE leak in front of other apps the user is currently working in.
            // Cancel any tooltip that tries to open on a control whose top-level
            // Window isn't active. Also covers our own child windows: when a
            // dialog is open the inactive main window stops showing hints.
            // Exception: with no modal dialog open, another SE window being the
            // active one (e.g. the undocked waveform has focus while hovering a
            // main window button) still means SE is foreground, so hints stay (#15046).
            ToolTip.IsOpenProperty.Changed.AddClassHandler<Control>((control, e) =>
            {
                if (e.NewValue is true
                    && TopLevel.GetTopLevel(control) is Window window
                    && !window.IsActive
                    && (WindowService.IsModalDialogOpen || !lifetime.Windows.Any(w => w.IsActive)))
                {
                    ToolTip.SetIsOpen(control, false);
                }
            });

            // Shift+Delete cut in every text box, in every window (#13711).
            NativeKeymap.AddShiftDeleteCut();

            // Double-click and Ctrl+Backspace/Delete keep combining marks inside the word (#16750).
            CombiningMarkWordSelection.Register();

            // Every text box and right-to-left text block follows its content direction,
            // in dialogs and menus as well as in the main editors.
            RightToLeftHelper.RegisterTextDirectionHandlers();

            // Context menus kept their first, too small size (#15965).
            PointerPopupPlacement.Initialize();
        }

        /// <summary>
        /// Avalonia's Windows defaults (WinUI composition over ANGLE) composite each frame with
        /// alpha, so on some NVIDIA setups a late frame lets the desktop show through for a moment
        /// (AvaloniaUI/Avalonia#10306, #13620). Redirection surface and the low-latency swap chain
        /// present opaquely; Software takes the GPU out entirely (and with it libmpv OpenGL).
        /// Null keeps Avalonia's own choice.
        /// </summary>
        private static Win32PlatformOptions? MakeWin32PlatformOptions()
        {
            if (!Enum.TryParse<WindowsRenderingModeType>(Se.Settings.Appearance.WindowsRenderingMode, out var mode))
            {
                return null;
            }

            return mode switch
            {
                WindowsRenderingModeType.RedirectionSurface => new Win32PlatformOptions
                {
                    CompositionMode = [Win32CompositionMode.RedirectionSurface],
                },
                WindowsRenderingModeType.LowLatencySwapChain => new Win32PlatformOptions
                {
                    CompositionMode = [Win32CompositionMode.LowLatencyDxgiSwapChain, Win32CompositionMode.RedirectionSurface],
                },
                WindowsRenderingModeType.Software => new Win32PlatformOptions
                {
                    RenderingMode = [Win32RenderingMode.Software],
                },
                _ => null,
            };
        }

        private static void SetupNativeMenu(Application app, ClassicDesktopStyleApplicationLifetime lifetime)
        {
            // Populate the "Subtitle Edit" app menu dropdown (About, Preferences…).
            // Standard macOS items (Hide, Quit, etc.) are auto-appended by Avalonia.
            if (OperatingSystem.IsMacOS())
            {
                Nikse.SubtitleEdit.Features.Main.Layout.InitNativeMacMenu.SetupAppMenu(app);
                Nikse.SubtitleEdit.Features.Main.Layout.MacHelpSearchInterop.TryRegister();
            }

            // mac finder "Send to"
            if (OperatingSystem.IsMacOS())
            {
                if (app.TryGetFeature(typeof(IActivatableLifetime)) is not IActivatableLifetime activatable)
                {
                    return;
                }

                activatable.Activated += (sender, e) =>
                {
                    // Clicking the Dock icon while SE is already running delivers a Reopen
                    // activation on every click, not just a double-click - AppKit uses the same
                    // callback for "bring the running app to the front" as it does for "the user
                    // wants a new window" (e.g. Finder, TextEdit). A single click must keep doing
                    // the former (the OS already brings existing windows forward on its own); only
                    // a second click landing within the standard double-click window counts as the
                    // latter, matching every other platform's "open" gesture (a second Windows
                    // process, a fresh Linux launch) handing the user a new, empty window.
                    if (e is ActivatedEventArgs reopenArgs && reopenArgs.Kind == ActivationKind.Reopen)
                    {
                        var now = Environment.TickCount64;
                        var isDoubleClick = now - _lastReopenActivationTicks <= DoubleClickIntervalMs;
                        _lastReopenActivationTicks = now;

                        // No editor window open (macOS keeps SE running after the last one
                        // closes): a Dock click opens one, as in every Mac app.
                        if (Nikse.SubtitleEdit.Features.Main.Layout.MainWindowFactory.OpenMainWindowCount == 0)
                        {
                            Dispatcher.UIThread.Post(Nikse.SubtitleEdit.Features.Main.Layout.MainWindowFactory.OpenNewWindow);
                            return;
                        }

                        if (isDoubleClick && lifetime.MainWindow != null)
                        {
                            Dispatcher.UIThread.Post(Nikse.SubtitleEdit.Features.Main.Layout.MainWindowFactory.OpenNewWindow);
                        }

                        return;
                    }

                    if (e is not FileActivatedEventArgs args || args.Kind != ActivationKind.File)
                    {
                        return;
                    }

                    foreach (var storageItem in args.Files)
                    {
                        var filePath = storageItem.Path.LocalPath;
                        if (System.IO.File.Exists(filePath))
                        {
                            FileOpenedViaActivation = true;
                            if (!StartupFileDecisionDone)
                            {
                                // Still starting up - the primary window's startup file
                                // decision (MainViewModel.OnLoaded) has not run its
                                // activation grace delay yet, so it will load this file
                                // itself instead of leaving its window empty.
                                PendingFileToOpen = filePath;
                            }
                            else
                            {
                                // Already running: macOS delivers this when a file is opened
                                // from Finder while SE is running, or dropped on the Dock
                                // icon. Open it in a new window instead of hijacking whichever
                                // window happens to be lifetime.MainWindow - matches Windows,
                                // where each Finder/Explorer open is a separate process and
                                // never touches existing windows.
                                Dispatcher.UIThread.Post(async () =>
                                {
                                    await Nikse.SubtitleEdit.Features.Main.Layout.MainWindowFactory.OpenNewWindowWithFile(filePath);
                                });
                            }

                            break;
                        }
                    }
                };
            }
        }

        private static void SetupDependencyInjection()
        {
            var collection = new ServiceCollection();
            collection.AddSubtitleEditServices();
            Locator.Services = collection.BuildServiceProvider();
        }

        private static bool _isFirstRun;

        private static void ApplyFirstRunLanguage()
        {
            try
            {
                var translation = SystemUiLanguage.GetFirstRunTranslation(
                    OperatingSystem.IsWindows() ? Se.DataFolder : null, SystemUiLanguage.GetPreferredLanguages());
                if (translation == null || translation == "English")
                {
                    return;
                }

                // The translation files are normally unpacked in the background once the main
                // window is up - too late for the first window. Unpack them now (first start only,
                // stamped with the version so the background pass has nothing left to do). Run on
                // the thread pool so the awaits never need the UI thread's synchronization context.
                Task.Run(() => new LanguageInitializer(new ZipUnpacker()).UpdateLanguagesIfNeeded())
                    .GetAwaiter().GetResult();

                if (!System.IO.File.Exists(System.IO.Path.Combine(Se.TranslationFolder, translation + ".json")))
                {
                    return;
                }

                Se.Settings.General.Language = translation;
                Se.LoadLanguage();
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "Could not apply the initial UI language");
            }
        }

        private static void SetupMainWindow(ClassicDesktopStyleApplicationLifetime lifetime)
        {
            lifetime.MainWindow = Nikse.SubtitleEdit.Features.Main.Layout.MainWindowFactory.Create(isPrimary: true);

            lifetime.Startup += (_, e) => ParseStartupArgs(e.Args);
        }

        // Accepts the first existing positional path as the subtitle file and any of
        // /video:<path>, --video:<path>, or --video <path> for the video file.
        // /video: is the legacy Subtitle Edit syntax kept for backwards compatibility
        // with existing user scripts (see discussion #11380).
        private static void ParseStartupArgs(string[] args)
        {
            string? subtitle = null;
            string? video = null;

            for (var i = 0; i < args.Length; i++)
            {
                var a = args[i];
                if (a.StartsWith("/video:", StringComparison.OrdinalIgnoreCase))
                {
                    video = a.Substring("/video:".Length);
                }
                else if (a.StartsWith("--video:", StringComparison.OrdinalIgnoreCase))
                {
                    video = a.Substring("--video:".Length);
                }
                else if (a.Equals("--video", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    video = args[++i];
                }
                else if (subtitle == null && System.IO.File.Exists(a))
                {
                    subtitle = a;
                }
            }

            if (subtitle != null)
            {
                PendingFileToOpen = subtitle;
                FileOpenedViaActivation = true;
            }

            if (!string.IsNullOrEmpty(video) && System.IO.File.Exists(video))
            {
                PendingVideoToOpen = video;
                FileOpenedViaActivation = true;
            }
        }

        private static bool HasBatchConvertUiArg(string[] args)
        {
            return args.Any(a => a.Equals("--batchconvertui", StringComparison.OrdinalIgnoreCase)
                              || a.Equals("/batchconvertui", StringComparison.OrdinalIgnoreCase));
        }

        private static void SetupBatchConvertOnlyWindow(ClassicDesktopStyleApplicationLifetime lifetime)
        {
            var vm = Locator.Services.GetRequiredService<BatchConvertViewModel>();
            var window = new BatchConvertWindow(vm)
            {
                Icon = UiUtil.GetSeIcon(),
            };

            UiTheme.ApplyScaleToWindow(window);

            lifetime.MainWindow = window;
        }
    }
}