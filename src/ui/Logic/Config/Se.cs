using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Common.TextLengthCalculator;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenAiCompatible;
using Nikse.SubtitleEdit.Logic.Config.Language;
using Nikse.SubtitleEdit.UiLogic.Ocr;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Logic.Config;

public class Se
{
    internal const int CurrentMacOsFontMigrationVersion = 1;
    internal const int CurrentShortcutsMigrationVersion = 6;
    internal const int CurrentLayoutMigrationVersion = 3;

    public static string Version { get; set; } = "v5.6.0-beta7";

    public SeGeneral General { get; set; } = new();
    public List<SeShortCut> Shortcuts { get; set; } = new();
    public List<SeCustomShortcut> CustomShortcuts { get; set; } = new();
    public int? ShortcutsMigrationVersion { get; set; }
    public string Color1 { get; set; } = "#ffff00ff";
    public string Color2 { get; set; } = "#ff0000ff";
    public string Color3 { get; set; } = "#00ff00ff";
    public string Color4 { get; set; } = "#00ffffff";
    public string Color5 { get; set; } = "#000000ff";
    public string Color6 { get; set; } = "#ffffffff";
    public string Color7 { get; set; } = "#ffa500ff";
    public string Color8 { get; set; } = "#ffc0cbff";
    public string Surround1Left { get; set; } = "♪";
    public string Surround1Right { get; set; } = "♪";
    public string Surround2Left { get; set; } = "♫";
    public string Surround2Right { get; set; } = "♫";
    public string Surround3Left { get; set; } = "[";
    public string Surround3Right { get; set; } = "]";
    public string Surround4Left { get; set; } = string.Empty;
    public string Surround4Right { get; set; } = string.Empty;
    public string Surround5Left { get; set; } = string.Empty;
    public string Surround5Right { get; set; } = string.Empty;
    public string Surround6Left { get; set; } = string.Empty;
    public string Surround6Right { get; set; } = string.Empty;
    public string Surround7Left { get; set; } = string.Empty;
    public string Surround7Right { get; set; } = string.Empty;
    public string Surround8Left { get; set; } = string.Empty;
    public string Surround8Right { get; set; } = string.Empty;
    public string Surround1Behavior { get; set; } = nameof(SurroundWithBehavior.Toggle);
    public string Surround2Behavior { get; set; } = nameof(SurroundWithBehavior.Toggle);
    public string Surround3Behavior { get; set; } = nameof(SurroundWithBehavior.Toggle);
    public string Surround4Behavior { get; set; } = nameof(SurroundWithBehavior.Toggle);
    public string Surround5Behavior { get; set; } = nameof(SurroundWithBehavior.Toggle);
    public string Surround6Behavior { get; set; } = nameof(SurroundWithBehavior.Toggle);
    public string Surround7Behavior { get; set; } = nameof(SurroundWithBehavior.Toggle);
    public string Surround8Behavior { get; set; } = nameof(SurroundWithBehavior.Toggle);
    public string Surround1Scope { get; set; } = nameof(SurroundWithScope.SelectionOrText);
    public string Surround2Scope { get; set; } = nameof(SurroundWithScope.SelectionOrText);
    public string Surround3Scope { get; set; } = nameof(SurroundWithScope.SelectionOrText);
    public string Surround4Scope { get; set; } = nameof(SurroundWithScope.SelectionOrText);
    public string Surround5Scope { get; set; } = nameof(SurroundWithScope.SelectionOrText);
    public string Surround6Scope { get; set; } = nameof(SurroundWithScope.SelectionOrText);
    public string Surround7Scope { get; set; } = nameof(SurroundWithScope.SelectionOrText);
    public string Surround8Scope { get; set; } = nameof(SurroundWithScope.SelectionOrText);
    public string CustomSearch1Name { get; set; } = "The Free Dictionary";
    public string CustomSearch1Url { get; set; } = "https://www.thefreedictionary.com/{0}";
    public string CustomSearch2Name { get; set; } = "Wikipedia";
    public string CustomSearch2Url { get; set; } = "https://en.wikipedia.org/wiki?search={0}";
    public string CustomSearch3Name { get; set; } = "DuckDuckGo";
    public string CustomSearch3Url { get; set; } = "https://duckduckgo.com/?q={0}";
    public string CustomSearch4Name { get; set; } = string.Empty;
    public string CustomSearch4Url { get; set; } = string.Empty;
    public string CustomSearch5Name { get; set; } = string.Empty;
    public string CustomSearch5Url { get; set; } = string.Empty;
    public SeFile File { get; set; } = new();
    public SeEdit Edit { get; set; } = new();
    public SeTools Tools { get; set; } = new();
    public SeOptions Options { get; set; } = new();
    public SeAutoTranslate AutoTranslate { get; set; } = new();
    public SeSync Synchronization { get; set; } = new();
    public SeSpellCheck SpellCheck { get; set; } = new();
    public SeAppearance Appearance { get; set; } = new();
    public SeAssa Assa { get; set; } = new();
    public SeSsa Ssa { get; set; } = new();
    public SeVideo Video { get; set; } = new();
    public SeWaveform Waveform { get; set; } = new();
    public SeBeautifyTimeCodes BeautifyTimeCodes { get; set; } = new();
    public SeFormats Formats { get; set; } = new();
    public SeOcr Ocr { get; set; } = new();
    public SePlugins Plugins { get; set; } = new();
    public SeProviders Providers { get; set; } = new();
    private static SeLanguage? _language;
    private static Se? _settings;

    // A successful settings or translation load supplies its own object graph.
    public static SeLanguage Language
    {
        get => System.Threading.LazyInitializer.EnsureInitialized(ref _language);
        set => _language = value;
    }

    public static Se Settings
    {
        get => System.Threading.LazyInitializer.EnsureInitialized(ref _settings);
        set => _settings = value;
    }

    public static readonly bool IsInstalledInProgramFiles;
    public static readonly bool IsPortable;
    public static readonly string ExePath;
    public static readonly string DataFolder;
    internal static string? SettingsFilePathOverride { get; set; }

    /// <summary>Name of the translation currently held in <see cref="Language"/>, so repeat
    /// <see cref="LoadLanguage()"/> calls for the same language skip the expensive deserialize.</summary>
    private static string? _loadedLanguage;

    static Se()
    {
        ExePath = AppContext.BaseDirectory;
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        // Portable mode - keeping data next to the executable - is a Windows notion: a zip
        // install that lives outside Program Files. Off Windows both folder paths come back
        // empty, and StartsWith(string.Empty) is always true, so every install already counted
        // as "in Program Files" and used the per-user data folder. That is the behaviour we
        // want off Windows, but it was reached by accident; state it outright, because flipping
        // it would move the data folder out from under existing macOS and Linux installs.
        IsInstalledInProgramFiles =
            !OperatingSystem.IsWindows() ||
            IsUnder(ExePath, programFiles) ||
            IsUnder(ExePath, programFilesX86);

        IsPortable = DetermineIsPortable(
            OperatingSystem.IsWindows(), ExePath, programFiles, programFilesX86, IsDirectoryWritable);

        static bool IsUnder(string path, string root) =>
            !string.IsNullOrEmpty(root) && path.StartsWith(root, StringComparison.OrdinalIgnoreCase);

        DataFolder = ResolveDataFolder(IsPortable, ExePath, GetApplicationDataFolder());

        try
        {
            Directory.CreateDirectory(DataFolder);
        }
        catch
        {
            SeLogger.Error("Error creating data folder: " + DataFolder);
        }

        // Sync libse Configuration so it uses the same data folder as Se.
        // Without this, Configuration.GetDataDirectory() uses its own heuristics and may
        // create or return %AppData%\Subtitle Edit even when running in portable mode.
        Configuration.DataDirectory = DataFolder;
        Configuration.BaseDirectory = Se.DataFolder;
        NetflixQualityCheck.NetflixCheckShotChange.ShotChangeDirectory = Se.ShotChangesFolder;
    }

    /// <summary>
    /// The per-user application-data folder - <c>%AppData%</c> on Windows, <c>$XDG_CONFIG_HOME</c>
    /// or <c>~/.config</c> on Linux, <c>~/Library/Application Support</c> on macOS.
    /// <para>
    /// The folder option matters off Windows. With the default (None) the runtime hands back an
    /// EMPTY string whenever the folder does not exist yet - a fresh account, a container, a
    /// sandboxed HOME - which quietly turned DataFolder into the relative "Subtitle Edit" and
    /// scattered settings, dictionaries and themes into whatever the working directory happened
    /// to be. DoNotVerify asks for the path only: it never touches the file system, so it cannot
    /// come back empty for a folder that is merely missing, and it cannot throw. Creating the
    /// folder is left to the guarded <see cref="Directory.CreateDirectory(string)"/> in the
    /// static constructor, which makes the whole chain and logs on failure. The Create option
    /// would create it here instead, but it throws when the folder is missing AND uncreatable
    /// (a read-only or non-existent HOME) - and a throw in the static constructor takes the app
    /// down at startup, before there is a window to report it in.
    /// </para>
    /// </summary>
    internal static string GetApplicationDataFolder()
        => Environment.GetFolderPath(
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify);

    /// <summary>
    /// Picks the data folder from the portable flag and the per-user application-data folder.
    /// Falls back to the executable folder when there is no application-data folder at all -
    /// <see cref="Environment.GetFolderPath(Environment.SpecialFolder)"/> still comes back empty
    /// off Windows when the home directory cannot be determined (no HOME and no passwd entry, as
    /// in a container running under an unknown uid) - so the result is always absolute and never
    /// resolves against the working directory. Split out of the static constructor because that
    /// reads the real environment and runs only once per process.
    /// </summary>
    internal static string ResolveDataFolder(bool isPortable, string exePath, string appDataFolder)
        => isPortable || string.IsNullOrEmpty(appDataFolder)
            ? exePath
            : Path.Combine(appDataFolder, "Subtitle Edit");

    /// <summary>
    /// Portable mode keeps data next to the executable. On Windows that is the case
    /// outside Program Files, and also inside it when the install folder is actually
    /// writable - a portable zip unpacked into a custom subfolder of Program Files
    /// with write permission granted should stay portable instead of being forced
    /// into %AppData% by the path alone. The writability probe only runs for
    /// Program Files installs, so a normal portable install touches nothing.
    /// Off Windows installs are never portable (see the static constructor).
    /// </summary>
    internal static bool DetermineIsPortable(
        bool isWindows,
        string exePath,
        string programFiles,
        string programFilesX86,
        Func<string, bool> isDirectoryWritable)
    {
        if (!isWindows)
        {
            return false;
        }

        static bool IsUnder(string path, string root) =>
            !string.IsNullOrEmpty(root) && path.StartsWith(root, StringComparison.OrdinalIgnoreCase);

        if (!IsUnder(exePath, programFiles) && !IsUnder(exePath, programFilesX86))
        {
            return true;
        }

        return isDirectoryWritable(exePath);
    }

    /// <summary>
    /// Whether a file can be created in <paramref name="folder"/>, by creating and
    /// deleting a uniquely named probe file. Checking ACLs instead would miss
    /// read-only media, redirected folders and antivirus blocks; the probe is the
    /// same operation portable mode needs for Settings.json.
    /// </summary>
    internal static bool IsDirectoryWritable(string folder)
    {
        var probe = Path.Combine(folder, ".se-write-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
            }

            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? _dictionariesFolder;
    public static string DictionariesFolder
    {
        get => _dictionariesFolder ?? Path.Combine(DataFolder, "Dictionaries");
        set => _dictionariesFolder = value;
    }
    public static string ThemesFolder => Path.Combine(DataFolder, "Themes");
    public static string TranslationPostProcessDictionariesFolder => Path.Combine(DictionariesFolder, "TranslationPostProcess");
    public static string FontsFolder => Path.Combine(DataFolder, "Fonts");
    public static string AutoBackupFolder => Path.Combine(DataFolder, "AutoBackup");

    /// <summary>
    /// Daily copies of Settings.json. A sub-folder of the subtitle auto-backup folder so the
    /// non-recursive subtitle scan never lists them, and so both live under one place to clean.
    /// </summary>
    public static string SettingsBackupFolder => Path.Combine(AutoBackupFolder, "Settings");
    public static string FfmpegFolder => Path.Combine(DataFolder, "ffmpeg");

    /// <summary>FFmpeg shared libraries (avcodec etc.) for the ffmpeg video player - kept apart from the static ffmpeg.exe above.</summary>
    public static string FfmpegLibFolder => Path.Combine(FfmpegFolder, "lib");
    public static string TextToSpeechFolder => Path.Combine(DataFolder, "TextToSpeech");
    public static string SpeechToTextFolder => Path.Combine(DataFolder, "SpeechToText");
    public static string CrispAsrFolder => Path.Combine(DataFolder, "CrispASR");
    public static string LlamaCppFolder => Path.Combine(DataFolder, "llama.cpp");
    // audio.cpp is a multi-model runtime (TTS, ASR, VAD, separation), so it sits at the top
    // level like CrispASR and llama.cpp rather than under a single feature's folder — the
    // binaries are shared the moment a second audio.cpp-backed engine is added.
    public static string AudioCppFolder => Path.Combine(DataFolder, "audio.cpp");
    public static string WaveformsFolder => Path.Combine(DataFolder, "Waveforms");
    public static string SpectrogramsFolder => Path.Combine(DataFolder, "Spectrograms");
    public static string ShotChangesFolder => Path.Combine(DataFolder, "ShotChanges");
    public static string TimeCodesFolder => Path.Combine(DataFolder, "TimeCodes");
    public static string ChaptersFolder => Path.Combine(DataFolder, "Chapters");
    public static string PluginsFolder => Path.Combine(DataFolder, "Plugins");

    /// <summary>Root for persistent per-plugin data folders; not scanned for plugins (no manifest).</summary>
    public static string PluginsDataFolder => Path.Combine(PluginsFolder, "Data");

    public static string OcrFolder => Path.Combine(DataFolder, "OCR");
    public static string TranslationFolder => Path.Combine(DataFolder, "Languages");
    // The folder name carries the PaddleOCR version the bundled standalone engine is built
    // from (3-7 = PaddleOCR 3.7 = PaddleOCR-Standalone v3.7.0; upstream re-aligned its tag
    // scheme to the PaddleOCR version, so v1.4.0 is followed by v3.7.0). Bump it whenever the
    // engine or the support-files bundle moves to a new PaddleOCR release: extracting a new
    // build over an old one would leave orphaned files from the previous Python/paddle
    // runtime, and the old models bundle is missing recognition models the current language
    // list offers (the 3.4 bundle has no PP-OCRv6 models, the 3.1 one has no arabic/cyrillic/
    // devanagari PP-OCRv5 or el/ta/te/th/ka models at all). A new folder means engine and
    // models always come from the same release.
    public static string PaddleOcrFolder => Path.Combine(OcrFolder, "PaddleOCR3-7");
    public static string PaddleOcrModelsFolder => Path.Combine(PaddleOcrFolder, "models");

    /// <summary>Install folders of superseded PaddleOCR versions, deleted after a new install succeeds.</summary>
    public static IReadOnlyList<string> PaddleOcrLegacyFolders => new[]
    {
        Path.Combine(OcrFolder, "PaddleOCR3-1"),
        Path.Combine(OcrFolder, "PaddleOCR3-4"),
    };
    public static string GoogleLensOcrFolder => Path.Combine(OcrFolder, "Google-Lens");
    public static string CrispEmbedFolder => Path.Combine(OcrFolder, "CrispEmbed");
    public static string VlcFolder => Path.Combine(DataFolder, "VLC");
    public static string SevenZipFolder => Path.Combine(DataFolder, "7Zip");
    private const string TesseractFolderName = "Tesseract";
    private const string LegacyTesseractFolderName = "Tesseract550";

    private static readonly Lazy<string> _tesseractDataFolder = new(ResolveTesseractDataFolder);

    // Holds the Tesseract binaries (Windows only) and the downloaded models (all platforms).
    // The name used to carry the Tesseract version, which orphaned every downloaded model on
    // each bump - and on macOS/Linux, where the binary comes from brew/apt, models were the
    // only thing in there. Rename it once, version-less, and move the old folder across.
    private static string ResolveTesseractDataFolder() => ResolveTesseractDataFolder(DataFolder);

    internal static string ResolveTesseractDataFolder(string dataFolder)
    {
        var folder = Path.Combine(dataFolder, TesseractFolderName);
        var legacyFolder = Path.Combine(dataFolder, LegacyTesseractFolderName);
        if (Directory.Exists(folder) || !Directory.Exists(legacyFolder))
        {
            return folder;
        }

        try
        {
            Directory.Move(legacyFolder, folder);
        }
        catch (Exception exception)
        {
            // Keep using the old folder rather than silently hiding the models that are in it.
            SeLogger.Error($"Could not move \"{legacyFolder}\" to \"{folder}\": {exception.Message}");
            return legacyFolder;
        }

        return folder;
    }

    private static readonly Lazy<string> _tesseractFolder = new(ResolveTesseractFolder);
    public static string TesseractFolder => _tesseractFolder.Value;

    private static string ResolveTesseractFolder()
    {
        if (OperatingSystem.IsWindows())
        {
            return _tesseractDataFolder.Value;
        }

        var folders = new List<string>();
        if (Directory.Exists("/opt/homebrew/Cellar/tesseract"))
        {
            foreach (var folder in Directory.EnumerateDirectories("/opt/homebrew/Cellar/tesseract"))
            {
                folders.Add(Path.Combine(folder, "bin"));
            }
        }

        folders.Add("/usr/local/bin");
        folders.Add("/usr/bin");
        folders.Add("/opt/homebrew/bin");
        folders.Add("/opt/local/bin");
        folders.Add("/app/bin"); // bundled into the Flatpak sandbox (issue #11646)

        foreach (var folder in folders)
        {
            var path = Path.Combine(folder, "tesseract");
            if (System.IO.File.Exists(path))
            {
                return folder;
            }
        }

        return _tesseractDataFolder.Value;
    }

    private static readonly Lazy<string> _tesseractModelFolder = new(ResolveTesseractModelFolder);
    public static string TesseractModelFolder => _tesseractModelFolder.Value;

    private static string ResolveTesseractModelFolder()
    {
        var modelFolder = Path.Combine(_tesseractDataFolder.Value, "tessdata");
        SeedBundledTesseractModels(modelFolder);
        return modelFolder;
    }

    // In the Flatpak sandbox the English model is bundled read-only at
    // /app/share/tessdata (issue #11646). Copy it into the writable model folder
    // on first use so OCR works out of the box; additional languages are still
    // downloaded into the same folder by DownloadTesseractModelViewModel.
    private static void SeedBundledTesseractModels(string modelFolder)
    {
        const string bundledEng = "/app/share/tessdata/eng.traineddata";
        if (!System.IO.File.Exists(bundledEng))
        {
            return;
        }

        try
        {
            var target = Path.Combine(modelFolder, "eng.traineddata");
            if (!System.IO.File.Exists(target))
            {
                Directory.CreateDirectory(modelFolder);
                System.IO.File.Copy(bundledEng, target);
            }
        }
        catch (Exception ex)
        {
            SeLogger.Error("Error seeding bundled Tesseract model: " + ex.Message);
        }
    }

    /// <summary>
    /// Number of configurable "surround with" slots (#14232). Slots are one-based; the ones left
    /// blank are simply hidden from the subtitle grid context menu.
    /// </summary>
    public const int SurroundWithSlotCount = 8;

    public string GetSurroundLeft(int slotNumber) => slotNumber switch
    {
        1 => Surround1Left,
        2 => Surround2Left,
        3 => Surround3Left,
        4 => Surround4Left,
        5 => Surround5Left,
        6 => Surround6Left,
        7 => Surround7Left,
        8 => Surround8Left,
        _ => string.Empty,
    };

    public string GetSurroundRight(int slotNumber) => slotNumber switch
    {
        1 => Surround1Right,
        2 => Surround2Right,
        3 => Surround3Right,
        4 => Surround4Right,
        5 => Surround5Right,
        6 => Surround6Right,
        7 => Surround7Right,
        8 => Surround8Right,
        _ => string.Empty,
    };

    public void SetSurround(int slotNumber, string left, string right)
    {
        switch (slotNumber)
        {
            case 1: Surround1Left = left; Surround1Right = right; break;
            case 2: Surround2Left = left; Surround2Right = right; break;
            case 3: Surround3Left = left; Surround3Right = right; break;
            case 4: Surround4Left = left; Surround4Right = right; break;
            case 5: Surround5Left = left; Surround5Right = right; break;
            case 6: Surround6Left = left; Surround6Right = right; break;
            case 7: Surround7Left = left; Surround7Right = right; break;
            case 8: Surround8Left = left; Surround8Right = right; break;
        }
    }

    /// <summary>
    /// What a "surround with" slot does when fired: toggle (default), always add, or only remove.
    /// Unknown or missing values fall back to toggle.
    /// </summary>
    public SurroundWithBehavior GetSurroundBehavior(int slotNumber)
    {
        var value = slotNumber switch
        {
            1 => Surround1Behavior,
            2 => Surround2Behavior,
            3 => Surround3Behavior,
            4 => Surround4Behavior,
            5 => Surround5Behavior,
            6 => Surround6Behavior,
            7 => Surround7Behavior,
            8 => Surround8Behavior,
            _ => null,
        };

        return Enum.TryParse<SurroundWithBehavior>(value, true, out var behavior) && Enum.IsDefined(behavior)
            ? behavior
            : SurroundWithBehavior.Toggle;
    }

    public void SetSurroundBehavior(int slotNumber, SurroundWithBehavior behavior)
    {
        var value = behavior.ToString();
        switch (slotNumber)
        {
            case 1: Surround1Behavior = value; break;
            case 2: Surround2Behavior = value; break;
            case 3: Surround3Behavior = value; break;
            case 4: Surround4Behavior = value; break;
            case 5: Surround5Behavior = value; break;
            case 6: Surround6Behavior = value; break;
            case 7: Surround7Behavior = value; break;
            case 8: Surround8Behavior = value; break;
        }
    }

    /// <summary>
    /// What text a "surround with" slot works on. Unknown or missing values fall back to
    /// "selection, else whole text".
    /// </summary>
    public SurroundWithScope GetSurroundScope(int slotNumber)
    {
        var value = slotNumber switch
        {
            1 => Surround1Scope,
            2 => Surround2Scope,
            3 => Surround3Scope,
            4 => Surround4Scope,
            5 => Surround5Scope,
            6 => Surround6Scope,
            7 => Surround7Scope,
            8 => Surround8Scope,
            _ => null,
        };

        return Enum.TryParse<SurroundWithScope>(value, true, out var scope) && Enum.IsDefined(scope)
            ? scope
            : SurroundWithScope.SelectionOrText;
    }

    public void SetSurroundScope(int slotNumber, SurroundWithScope scope)
    {
        var value = scope.ToString();
        switch (slotNumber)
        {
            case 1: Surround1Scope = value; break;
            case 2: Surround2Scope = value; break;
            case 3: Surround3Scope = value; break;
            case 4: Surround4Scope = value; break;
            case 5: Surround5Scope = value; break;
            case 6: Surround6Scope = value; break;
            case 7: Surround7Scope = value; break;
            case 8: Surround8Scope = value; break;
        }
    }

    /// <summary>
    /// Number of custom shortcut slots ("Custom shortcut 1-8"), each a list of steps.
    /// </summary>
    public const int CustomShortcutSlotCount = 8;

    public SeCustomShortcut GetCustomShortcut(int slotNumber)
    {
        var index = slotNumber - 1;
        return CustomShortcuts != null && index >= 0 && index < CustomShortcuts.Count && CustomShortcuts[index] != null
            ? CustomShortcuts[index]
            : new SeCustomShortcut();
    }

    public void SetCustomShortcut(int slotNumber, SeCustomShortcut customShortcut)
    {
        if (slotNumber < 1 || slotNumber > CustomShortcutSlotCount)
        {
            return;
        }

        CustomShortcuts ??= new List<SeCustomShortcut>();
        while (CustomShortcuts.Count < CustomShortcutSlotCount)
        {
            CustomShortcuts.Add(new SeCustomShortcut());
        }

        CustomShortcuts[slotNumber - 1] = customShortcut;
    }

    /// <summary>
    /// Number of configurable "search via" slots (name + URL, SE 4 parity). Slots are one-based;
    /// a slot without a URL is hidden from the text box context menu.
    /// </summary>
    public const int CustomSearchSlotCount = 5;

    public string GetCustomSearchName(int slotNumber) => slotNumber switch
    {
        1 => CustomSearch1Name,
        2 => CustomSearch2Name,
        3 => CustomSearch3Name,
        4 => CustomSearch4Name,
        5 => CustomSearch5Name,
        _ => string.Empty,
    };

    public string GetCustomSearchUrl(int slotNumber) => slotNumber switch
    {
        1 => CustomSearch1Url,
        2 => CustomSearch2Url,
        3 => CustomSearch3Url,
        4 => CustomSearch4Url,
        5 => CustomSearch5Url,
        _ => string.Empty,
    };

    public void SetCustomSearch(int slotNumber, string name, string url)
    {
        switch (slotNumber)
        {
            case 1: CustomSearch1Name = name; CustomSearch1Url = url; break;
            case 2: CustomSearch2Name = name; CustomSearch2Url = url; break;
            case 3: CustomSearch3Name = name; CustomSearch3Url = url; break;
            case 4: CustomSearch4Name = name; CustomSearch4Url = url; break;
            case 5: CustomSearch5Name = name; CustomSearch5Url = url; break;
        }
    }

    public void InitializeMainShortcuts(MainViewModel vm)
    {
        MigrateShortcuts();

        AddMissingShortcutDefaults(ShortcutsMain.GetDefaultShortcuts(vm));
    }

    internal void AddMissingShortcutDefaults(List<SeShortCut> defaults)
    {
        if (Shortcuts.Count == 0)
        {
            Shortcuts = defaults;
            return;
        }

        var existing = new HashSet<string>(Shortcuts.Select(s => s.ActionName), StringComparer.Ordinal);
        foreach (var def in defaults)
        {
            if (existing.Contains(def.ActionName))
            {
                continue;
            }

            // New desktop defaults must not take a key the user already assigned, even
            // if the stored binding uses an older modifier or punctuation token.
            if ((ShortcutsMain.IsLinuxDesktopDefault(def.ActionName) || def.ActionName == nameof(MainViewModel.ShowTwoPointSyncCommand)) &&
                Shortcuts.Any(shortcut => MatchesShortcutChord(shortcut.Keys, def.Keys)))
            {
                continue;
            }

            Shortcuts.Add(def);
        }
    }

    private static bool MatchesShortcutChord(List<string> storedKeys, List<string> defaultKeys)
    {
        if (storedKeys.Count != defaultKeys.Count)
        {
            return false;
        }

        var keys = new List<string>(storedKeys);
        ShortcutManager.MigrateLegacyOemKeys(keys);
        return string.Equals(ShortcutsMain.MakeChordKey(keys), ShortcutsMain.MakeChordKey(defaultKeys), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// One-time shortcut migrations, versioned like <see cref="MigrateMacOsFontSettings"/> so a
    /// binding the user re-assigns afterwards is never touched again.
    ///
    /// Version 1: v5.0.0 - v5.2.0-beta1 shipped F10 as the default for "set end and go to next",
    /// and any visit to the Shortcuts window persisted that default to Settings.json. Once the
    /// F10-suppression check from #12504 landed, the persisted default permanently disabled the
    /// standard F10 menu-bar activation (#13083). The default is gone now, and the stale persisted
    /// copy - indistinguishable from a user assignment - is cleared here once; users who really
    /// want F10 on the action can assign it again and it will stick.
    ///
    /// Version 2: "Text box: Delete selection (no clipboard)" grew into the forward-delete
    /// (Delete key) command and was renamed; the persisted entry is renamed with it so user
    /// assignments - including a deliberately cleared binding - survive.
    ///
    /// Version 4 (macOS only): several defaults moved off standard macOS shortcuts (#14941, see
    /// <see cref="ShortcutsMain.MacOsDefaultChanges"/>). Bindings still on the old default move to
    /// the new one, unless another action already uses the new keys.
    ///
    /// Version 5: v5.3.0 betas shipped Ctrl+Shift+V (Cmd+Shift+V on macOS) as the default for the
    /// voice manager, which "fill selected lines with clipboard text" already had (#15326). The
    /// voice manager has no default now, and bindings still on the stale default are cleared.
    ///
    /// Version 6 (Windows/Linux only): v5.0.0-beta20 - v5.2.0-beta16 shipped Shift+Backspace as the
    /// default for "delete selection", later renamed to forward delete (version 2). The default is
    /// macOS-only now, but the persisted copy stayed, so holding Shift while typing capitals made
    /// Backspace delete the character after the caret - nothing at the end of the text (#15717).
    /// </summary>
    internal void MigrateShortcuts()
    {
        MigrateShortcuts(OperatingSystem.IsMacOS());
    }

    internal void MigrateShortcuts(bool isMacOS)
    {
        var fromVersion = ShortcutsMigrationVersion.GetValueOrDefault();
        if (fromVersion >= CurrentShortcutsMigrationVersion)
        {
            return;
        }

        ShortcutsMigrationVersion = CurrentShortcutsMigrationVersion;

        if (fromVersion < 1)
        {
            foreach (var shortcut in Shortcuts)
            {
                if (shortcut.ActionName == nameof(MainViewModel.WaveformSetEndAndGoToNextCommand) &&
                    shortcut.Keys.Count == 1 &&
                    shortcut.Keys[0].Equals(nameof(Avalonia.Input.Key.F10), StringComparison.OrdinalIgnoreCase))
                {
                    shortcut.Keys.Clear();
                }
            }
        }

        if (fromVersion < 2)
        {
            foreach (var shortcut in Shortcuts)
            {
                if (shortcut.ActionName == "TextBoxDeleteSelectionCommand")
                {
                    shortcut.ActionName = nameof(MainViewModel.TextBoxDeleteForwardCommand);
                }
            }
        }

        if (fromVersion < 3 && isMacOS)
        {
            // The old macOS default Option+Shift+Cmd+D never reached the app (#14508); the default
            // gained Control, so move users who still sit on the dead chord onto the new one.
            foreach (var shortcut in Shortcuts)
            {
                if (shortcut.ActionName == nameof(MainViewModel.OpenDataFolderCommand) &&
                    IsSameKeys(shortcut.Keys, ["Win", "Alt", "Shift", "D"]))
                {
                    shortcut.Keys = ["Ctrl", "Win", "Alt", "Shift", "D"];
                }
            }
        }

        if (fromVersion < 4 && isMacOS)
        {
            MigrateMacOsDefaultShortcuts();
        }

        if (fromVersion < 5)
        {
            string[] oldVoiceManagerKeys = [isMacOS ? "Win" : "Control", "Shift", "V"];
            foreach (var shortcut in Shortcuts)
            {
                if (shortcut.ActionName == nameof(MainViewModel.ShowVideoVoiceManagerCommand) &&
                    shortcut.Keys != null &&
                    IsSameKeys([.. shortcut.Keys.Select(ShortcutManager.NormalizeKeyToken)], oldVoiceManagerKeys))
                {
                    shortcut.Keys.Clear();
                }
            }
        }

        if (fromVersion < 6 && !isMacOS)
        {
            foreach (var shortcut in Shortcuts)
            {
                if (shortcut.ActionName == nameof(MainViewModel.TextBoxDeleteForwardCommand) &&
                    shortcut.Keys != null &&
                    IsSameKeys([.. shortcut.Keys.Select(ShortcutManager.NormalizeKeyToken)], ["Shift", nameof(Avalonia.Input.Key.Back)]))
                {
                    shortcut.Keys.Clear();
                }
            }
        }
    }

    private void MigrateMacOsDefaultShortcuts()
    {
        var moves = new List<(SeShortCut Shortcut, string[] NewKeys)>();
        foreach (var change in ShortcutsMain.MacOsDefaultChanges)
        {
            foreach (var shortcut in Shortcuts)
            {
                if (shortcut.ActionName == change.ActionName && IsSameKeys(shortcut.Keys, change.OldKeys))
                {
                    moves.Add((shortcut, change.NewKeys));
                }
            }
        }

        ApplyShortcutMoves(Shortcuts, moves);
    }

    /// <summary>
    /// The way back, for shortcuts exported on macOS and imported on Windows/Linux: bindings on a
    /// macOS-only default (<see cref="ShortcutsMain.MacOsDefaultChanges"/>, and the Control added
    /// to "open data folder" in version 3) go to the default every system shares - still with the
    /// macOS modifier names, the caller renames those. Without it Cmd+G (find next) and Ctrl+G
    /// (go to line) both became Ctrl+G, and Delete no longer deleted lines.
    /// </summary>
    internal static void RevertMacOsDefaultShortcuts(List<SeShortCut> shortcuts)
    {
        var moves = new List<(SeShortCut Shortcut, string[] NewKeys)>();
        foreach (var shortcut in shortcuts)
        {
            if (shortcut.Keys == null)
            {
                continue;
            }

            foreach (var change in ShortcutsMain.MacOsDefaultChanges)
            {
                if (change.NewKeys.Length > 0 && shortcut.ActionName == change.ActionName && IsSameKeys(shortcut.Keys, change.NewKeys))
                {
                    moves.Add((shortcut, change.OldKeys));
                }
            }

            if (shortcut.ActionName == nameof(MainViewModel.OpenDataFolderCommand) &&
                IsSameKeys(shortcut.Keys, ["Ctrl", "Win", "Alt", "Shift", "D"]))
            {
                moves.Add((shortcut, ["Win", "Alt", "Shift", "D"]));
            }
        }

        ApplyShortcutMoves(shortcuts, moves);
    }

    private static void ApplyShortcutMoves(List<SeShortCut> shortcuts, List<(SeShortCut Shortcut, string[] NewKeys)> moves)
    {
        // Never create a duplicate binding: skip a move whose new keys are held by an action that
        // stays put. Skipping one can block another (Cmd+G only frees up when go-to-line moves),
        // so repeat until nothing changes.
        bool skipped;
        do
        {
            skipped = false;
            foreach (var move in moves.ToList())
            {
                if (move.NewKeys.Length > 0 &&
                    shortcuts.Any(s => s.Keys != null && !moves.Any(m => ReferenceEquals(m.Shortcut, s)) && IsSameKeys(s.Keys, move.NewKeys)))
                {
                    moves.Remove(move);
                    skipped = true;
                }
            }
        } while (skipped);

        foreach (var (shortcut, newKeys) in moves)
        {
            shortcut.Keys = [.. newKeys];
        }
    }

    private static bool IsSameKeys(List<string> keys, string[] expected)
    {
        return keys.Count == expected.Length &&
               !keys.Except(expected, StringComparer.OrdinalIgnoreCase).Any() &&
               !expected.Except(keys, StringComparer.OrdinalIgnoreCase).Any();
    }

    public static void SaveSettings()
    {
        var settingsFileName = GetSettingsFilePath();
        SaveSettings(settingsFileName);
    }

    public static void SaveSettings(string settingsFileName)
    {
        var directory = Path.GetDirectoryName(settingsFileName);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        try
        {
            // Atomic write: serialize directly to a temp file (UTF-8, no string round-trip)
            // and replace, so a process kill mid-write can't leave a truncated settings file.
            var tempFileName = settingsFileName + ".tmp";
            using (var stream = System.IO.File.Create(tempFileName))
            {
                JsonSerializer.Serialize(stream, Settings, SeJsonContext.Default.Se);
            }

            System.IO.File.Move(tempFileName, settingsFileName, overwrite: true);
        }
        catch (Exception exception)
        {
            // Log with context (e.g. no write access to the data folder) and rethrow so callers
            // that can show UI - like the settings dialog - can tell the user the save failed
            // instead of it disappearing silently (#12180).
            Se.LogError(exception, $"Failed to save settings to '{settingsFileName}'");
            throw;
        }

        UpdateLibSeSettings();
    }

    public static void LoadSettings()
    {
        var settingsFileName = GetSettingsFilePath();
        LoadSettings(settingsFileName);
    }

    public static string GetSettingsFilePath()
    {
        return SettingsFilePathOverride ?? Path.Combine(DataFolder, "Settings.json");
    }

    public static void LoadSettings(string settingsFileName)
    {
        // Only the deserialize is conditional. Returning early on a missing file also skipped
        // UpdateLibSeSettings() - the single bridge onto libse's Configuration.Settings - so on a
        // first run libse kept its own defaults for the whole session. Among them
        // RememberUseAlwaysList, which gates every <lang>_UseAlways.xml load and save, so spell
        // check's "Change all" was silently session-only until the first settings save.
        var settingsFileExists = System.IO.File.Exists(settingsFileName);
        if (settingsFileExists)
        {
            Settings = TryDeserializeSettings(settingsFileName) ?? new Se();
            SetDefaultValues();
        }

        ApplyLoadedSettings(settingsFileExists);
    }

    /// <summary>
    /// Loads a settings file the way <see cref="LoadSettings(string)"/> does, but only replaces
    /// the live <see cref="Settings"/> when the file parses. A truncated or foreign file leaves
    /// the current settings untouched and returns false, where <see cref="LoadSettings(string)"/>
    /// falls back to defaults so the app can still start - the right call at startup, the wrong
    /// one when the user picks a backup to restore.
    /// </summary>
    public static bool TryLoadSettings(string settingsFileName)
    {
        if (!System.IO.File.Exists(settingsFileName))
        {
            return false;
        }

        var loaded = TryDeserializeSettings(settingsFileName);
        if (loaded == null)
        {
            return false;
        }

        Settings = loaded;
        SetDefaultValues();
        ApplyLoadedSettings(settingsFileExists: true);
        return true;
    }

    private static Se? TryDeserializeSettings(string settingsFileName)
    {
        try
        {
            // Stream + source-generated metadata: no UTF-16 string round-trip and no
            // runtime reflection over the settings type graph.
            using var stream = System.IO.File.OpenRead(settingsFileName);
            return JsonSerializer.Deserialize(stream, SeJsonContext.Default.Se);
        }
        catch (Exception exception)
        {
            Se.LogError(exception);
            return null;
        }
    }

    /// <summary>Post-load migrations and the libse bridge, shared by every load path.</summary>
    private static void ApplyLoadedSettings(bool settingsFileExists)
    {
        MigrateMacOsFontSettings(Settings.Appearance, OperatingSystem.IsMacOS(), settingsFileExists);
        MigrateMacOsVideoPlayer(Settings.Video, OperatingSystem.IsMacOS());
        MigrateLayoutNumber(Settings.General, Settings.Appearance, Settings.Waveform);
        MigrateGridAlternatingRowColor(Settings.Appearance);
        OpenAiSttModelRetirement.Migrate(Settings.Tools, DateTime.Today);

        UpdateLibSeSettings();

        // Startup-only: the libse mirror of these is session truth - Ebu.LoadSubtitle re-seeds it
        // from every loaded STL file - so the persisted values may only win before any file is
        // open (see the note in UpdateLibSeSettings).
        Configuration.Settings.SubtitleSettings.EbuStlTeletextUseBox = Settings.File.EbuSaveOptions.TeletextUseBox;
        Configuration.Settings.SubtitleSettings.EbuStlTeletextUseDoubleHeight = Settings.File.EbuSaveOptions.TeletextUseDoubleHeight;
        ApplyStartupOnlyDCinemaSettings();
    }

    internal static void MigrateMacOsVideoPlayer(SeVideo video, bool isMacOs)
    {
        if (!isMacOs || video.MacOsMetalMigrationApplied)
        {
            return;
        }

        // Older settings stored the OpenGL default just like an explicit selection.
        if (string.Equals(video.VideoPlayer, VideoPlayerName.MpvOpenGl, StringComparison.OrdinalIgnoreCase))
        {
            video.VideoPlayer = VideoPlayerName.MpvMetal;
        }

        // Mark every macOS profile so a later switch back to OpenGL sticks.
        video.MacOsMetalMigrationApplied = true;
    }

    internal static void MigrateMacOsFontSettings(SeAppearance appearance, bool isMacOs, bool isLegacySettings)
    {
        if (!isMacOs || appearance.MacOsFontMigrationVersion.GetValueOrDefault() >= CurrentMacOsFontMigrationVersion)
        {
            return;
        }

        if (isLegacySettings && appearance.FontName is ".AppleSystemUIFont" or "Default")
        {
            appearance.FontName = "Helvetica Neue";
        }

        // Once marked, a later explicit System Font selection must remain untouched.
        appearance.MacOsFontMigrationVersion = CurrentMacOsFontMigrationVersion;
    }

    /// <summary>
    /// Version 1: the light alternating row color default went from #F5F5F5 to #E6E6E6
    /// (#16779). A saved #F5F5F5 is the untouched old default, so it moves along once; any
    /// other color was picked by the user and stays.
    /// </summary>
    internal static void MigrateGridAlternatingRowColor(SeAppearance appearance)
    {
        if (appearance.GridAlternatingRowColorMigrationVersion.GetValueOrDefault() >= SeAppearance.CurrentGridAlternatingRowColorMigrationVersion)
        {
            return;
        }

        if (string.Equals(appearance.GridAlternatingRowColor, SeAppearance.OldDefaultGridAlternatingRowColor.FromColorToHex(), StringComparison.OrdinalIgnoreCase))
        {
            appearance.GridAlternatingRowColor = SeAppearance.DefaultGridAlternatingRowColor.FromColorToHex();
        }

        appearance.GridAlternatingRowColorMigrationVersion = SeAppearance.CurrentGridAlternatingRowColorMigrationVersion;
    }

    /// <summary>
    /// Version 1: layouts 12 and 13 (text box below the video player, issue #14812) were inserted
    /// before the "no video" layout, which moved from 12 to 14. A persisted 12 from before that
    /// still means "no video", so it is moved along once.
    /// <para>
    /// Version 2: the editor-style layout (timeline with video and subtitle rows) took number 14,
    /// and "no video" moved on to 15 to stay last in the picker. The steps run in order, so a
    /// settings file from before version 1 goes 12 -> 14 -> 15.
    /// </para>
    /// <para>
    /// Version 3: layout 14 became the dubbing layout. Its quality control panel and track rows
    /// are settings now, so someone on the old layout 14 goes to layout 1 with both switched on -
    /// the same panes in nearly the same places.
    /// </para>
    /// </summary>
    internal static void MigrateLayoutNumber(SeGeneral general, SeAppearance? appearance = null, SeWaveform? waveform = null)
    {
        var version = general.LayoutMigrationVersion.GetValueOrDefault();
        if (version >= CurrentLayoutMigrationVersion)
        {
            return;
        }

        if (version < 1 && general.LayoutNumber == 12)
        {
            general.LayoutNumber = 14;
        }

        if (version < 2 && general.LayoutNumber == 14)
        {
            general.LayoutNumber = 15;
        }
        else if (version < 3 && general.LayoutNumber == 14)
        {
            general.LayoutNumber = 1;
            if (appearance != null)
            {
                appearance.ShowErrorsAndBookmarksPanel = true;
            }

            if (waveform != null)
            {
                waveform.ShowTimelineTracks = true;
            }
        }

        general.LayoutMigrationVersion = CurrentLayoutMigrationVersion;
    }

    /// <summary>
    /// Version 1: Mistral and OpenRouter API keys used to be stored per feature (Translate, OCR,
    /// speech-to-text, text-to-speech), so a user with one account had to paste the same key
    /// several times. They now live in <see cref="SeProviders"/>; this copies the first
    /// non-empty old key in, unless a shared key is already set. The old properties are left
    /// as they are so a downgrade still finds its keys.
    /// </summary>
#pragma warning disable CS0618 // reading the legacy per-feature keys is the point here
    internal static void MigrateProviderApiKeys(Se settings)
    {
        settings.Providers ??= new SeProviders();
        var providers = settings.Providers;
        if (providers.MigrationVersion.GetValueOrDefault() >= SeProviders.CurrentMigrationVersion)
        {
            return;
        }

        var tts = settings.Video?.TextToSpeech;
        if (string.IsNullOrWhiteSpace(providers.MistralApiKey))
        {
            providers.MistralApiKey = FirstNonEmpty(
                settings.AutoTranslate?.MistralApiKey,
                settings.Ocr?.MistralApiKey,
                tts?.MistralApiKey);
        }

        if (string.IsNullOrWhiteSpace(providers.OpenRouterApiKey))
        {
            providers.OpenRouterApiKey = FirstNonEmpty(
                settings.AutoTranslate?.OpenRouterApiKey,
                tts?.OpenRouterTtsApiKey,
                settings.Tools?.OpenRouterSttApiKey);
        }

        providers.MigrationVersion = SeProviders.CurrentMigrationVersion;

        static string FirstNonEmpty(params string?[] values)
            => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;
    }
#pragma warning restore CS0618

    /// <summary>
    /// Moves a settings file still holding the pre-#14221 llama.cpp OCR prompt onto the current
    /// default. That prompt asked the models to "preserve line breaks", which measurably merged
    /// two-line subtitles into one (see <see cref="SeOcrDefaults.LlamaCppOcrPrompt"/>), and the
    /// default is persisted, so without this only fresh installs would ever get the fix. Matched
    /// verbatim: a user who has edited the prompt at all keeps their own version.
    /// </summary>
    internal static void MigrateLlamaCppOcrPrompt(SeOcr ocr)
    {
        const string legacyPrompt = "Extract all text exactly as written. The language is {language}. Preserve line breaks.";
        if (ocr.LlamaCppOcrPrompt?.Trim() == legacyPrompt)
        {
            ocr.LlamaCppOcrPrompt = SeOcrDefaults.LlamaCppOcrPrompt;
        }
    }

    /// <summary>
    /// Drops "-vsync vfr" from a settings file written before ffmpeg 9. ffmpeg 9 removed the
    /// long-deprecated -vsync option, so it aborts with "Unrecognized option 'vsync'" and shot
    /// change detection silently finds nothing. The option was a no-op for this command line
    /// (the output goes to "-f null -"), so removing it changes nothing on older ffmpeg builds.
    /// A user who has edited the arguments in any other way keeps their own version.
    /// </summary>
    /// <summary>
    /// Makes sure the video controls layout has one item per type, and moves the old "Show stop
    /// button" / "Show full-screen button" settings into the items' visibility (#15286).
    /// </summary>
    internal static void MigrateVideoControlsItems(SeVideo video)
    {
        video.ControlsItems = SeVideoControlsItem.Normalize(video.ControlsItems);

        if (video.ShowStopButton == false)
        {
            video.ControlsItems.First(p => p.Type == SeVideoControlsItemType.Stop).IsVisible = false;
        }

        if (video.ShowFullscreenButton == false)
        {
            video.ControlsItems.First(p => p.Type == SeVideoControlsItemType.FullScreen).IsVisible = false;
        }

        video.ShowStopButton = null;
        video.ShowFullscreenButton = null;
    }

    internal static void MigrateShotChangesFfmpegArguments(SeVideo video)
    {
        var arguments = video.ShowChangesFFmpegArguments;
        if (string.IsNullOrEmpty(arguments))
        {
            return;
        }

        const string option = "-vsync ";
        var index = arguments.IndexOf(option, StringComparison.Ordinal);
        if (index < 0)
        {
            return;
        }

        while (index >= 0)
        {
            // -vsync takes a value ("vfr", "0", ...); drop that too, plus the space in front of
            // the option so the remaining arguments stay separated by single spaces.
            var end = arguments.IndexOf(' ', index + option.Length);
            if (end < 0)
            {
                end = arguments.Length;
            }

            var start = index > 0 && arguments[index - 1] == ' ' ? index - 1 : index;
            arguments = arguments.Remove(start, end - start);
            index = arguments.IndexOf(option, StringComparison.Ordinal);
        }

        video.ShowChangesFFmpegArguments = arguments.Trim();
    }

    /// <summary>
    /// Resets a persisted mpv "audio-buffer" of 0.05 s - the default SE shipped from 5.2.0
    /// beta 20 through rc2 - back to "use mpv's default". A buffer that small let ordinary
    /// audio-thread hiccups underrun the device; mpv then stops audio, refills, restarts, and
    /// its clock stands still meanwhile, seen as the waveform cursor and time display freezing
    /// for up to a second or two, worst around pause/resume (#14523). The value is persisted
    /// with the rest of the settings, so without this only fresh installs would get the fix.
    /// Matched to the shipped value only: anyone who set a different buffer keeps it.
    /// </summary>
    internal static void MigrateMpvAudioBuffer(SeVideo video)
    {
        const double legacyDefault = 0.05;
        if (Math.Abs(video.MpvAudioBufferSeconds - legacyDefault) < 0.0001)
        {
            video.MpvAudioBufferSeconds = 0;
        }
    }

    /// <summary>
    /// Loads the UI translation named in <see cref="Settings"/>.General.Language into the global
    /// <see cref="Language"/>. Must run before the main window is built: on macOS the native menu
    /// bar is constructed at startup and reads <see cref="Language"/> directly, so the translation
    /// has to be in place by then or the menu bar renders in English (issue #11505). English — or a
    /// missing/unreadable translation file — leaves the built-in English defaults untouched.
    /// Returns true when <see cref="Language"/> changed.
    /// </summary>
    public static bool LoadLanguage()
    {
        Settings.General.Language ??= "English";

        // Open/Save panels and other macOS-drawn UI follow the same language (takes effect when
        // AppKit starts, so the call before the first window is the one that counts).
        MacDocumentWindow.SyncSystemLanguage(Settings.General.Language);
        if (Settings.General.Language == "English")
        {
            // The built-in strings are English, but a translation loaded earlier in the session
            // stays in place until dropped - a reset or an import back to English otherwise only
            // took effect after a restart (#15944).
            if (_loadedLanguage == null || _loadedLanguage == "English")
            {
                return false;
            }

            Language = new SeLanguage();
            _loadedLanguage = null;
            return true;
        }

        // MainView.Build() repeats this for each editor window. Reuse the active translation.
        if (_loadedLanguage == Settings.General.Language)
        {
            return false;
        }

        try
        {
            var jsonFileName = Path.Combine(TranslationFolder, Settings.General.Language + ".json");
            if (!System.IO.File.Exists(jsonFileName))
            {
                return false;
            }

            using var stream = System.IO.File.OpenRead(jsonFileName);
            var language = TranslationReader.Read(stream);
            if (language != null)
            {
                Language = language;
                _loadedLanguage = Settings.General.Language;
                return true;
            }
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Failed to load UI language");
        }

        return false;
    }

    /// <summary>The translation currently in <see cref="Language"/>; null means the built-in English.</summary>
    public static string? LoadedLanguageName => _loadedLanguage;

    /// <summary>
    /// Loads a translation file chosen at runtime (Options > Language) into <see cref="Language"/>.
    /// Goes through here rather than assigning <see cref="Language"/> directly so the
    /// already-loaded marker stays in step and a later <see cref="LoadLanguage()"/> — e.g. from a
    /// new editor window — doesn't skip a language it hasn't actually loaded.
    /// </summary>
    public static async Task LoadLanguageFromFileAsync(string jsonFileName)
    {
        try
        {
            await using var stream = System.IO.File.OpenRead(jsonFileName);
            var language = await TranslationReader.ReadAsync(stream);
            Language = language ?? new SeLanguage();
            _loadedLanguage = language == null ? null : Path.GetFileNameWithoutExtension(jsonFileName);
            MacDocumentWindow.SyncSystemLanguage(_loadedLanguage ?? "English");
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Failed to load UI language from " + jsonFileName);
            Language = new SeLanguage();
            _loadedLanguage = null;
        }
    }

    private static void SetDefaultValues()
    {
        if (Settings.Tools == null)
        {
            Settings.Tools = new();
        }

        if (Settings.AutoTranslate == null)
        {
            Settings.AutoTranslate = new();
        }

        Settings.AutoTranslate.EnsureOpenAiAdvancedProfiles();

        if (Settings.File == null)
        {
            Settings.File = new();
        }

        if (Settings.Edit == null)
        {
            Settings.Edit = new();
        }

        if (Settings.Options == null)
        {
            Settings.Options = new();
        }

        if (Settings.General == null)
        {
            Settings.General = new();
        }

        // Custom continuation style is a nested object; an old settings file (or hand edit)
        // may omit it, so guard against null before the libse bridge dereferences it.
        if (Settings.General.CustomContinuationStyle == null)
        {
            Settings.General.CustomContinuationStyle = new();
        }

        if (Settings.General.Profiles != null)
        {
            foreach (var profile in Settings.General.Profiles)
            {
                if (profile.CustomContinuationStyle == null)
                {
                    profile.CustomContinuationStyle = new();
                }
            }
        }

        if (Settings.Synchronization == null)
        {
            Settings.Synchronization = new();
        }

        if (Settings.SpellCheck == null)
        {
            Settings.SpellCheck = new();
        }

        if (Settings.Appearance == null)
        {
            Settings.Appearance = new();
        }

        if (Settings.Assa == null)
        {
            Settings.Assa = new();
        }

        if (Settings.Video == null)
        {
            Settings.Video = new();
        }

        MigrateShotChangesFfmpegArguments(Settings.Video);
        MigrateMpvAudioBuffer(Settings.Video);

        MigrateVideoControlsItems(Settings.Video);

        if (Settings.Waveform == null)
        {
            Settings.Waveform = new();
        }

        // Add toolbar items introduced after an older settings file was written (e.g. VideoSeek),
        // so the waveform toolbar's per-type lookup never misses and new items are customizable.
        Settings.Waveform.EnsureAllToolbarItems();

        if (Settings.BeautifyTimeCodes == null)
        {
            Settings.BeautifyTimeCodes = new();
        }

        Settings.BeautifyTimeCodes.CustomProfiles ??= new();

        if (Settings.Ocr == null)
        {
            Settings.Ocr = new();
        }

        MigrateLlamaCppOcrPrompt(Settings.Ocr);

        if (Settings.Formats == null)
        {
            Settings.Formats = new SeFormats();
        }

        if (Settings.Plugins == null)
        {
            Settings.Plugins = new SePlugins();
        }

        if (Settings.Providers == null)
        {
            Settings.Providers = new SeProviders();
        }

        Settings.Tools.RemoveTextForHi ??= new();
        Settings.Tools.RemoveTextForHi.MigrateFullInterjectionLists();

        MigrateProviderApiKeys(Settings);

        if (Settings.Tools.FixCommonErrors.Profiles.Count == 0)
        {
            Settings.Tools.FixCommonErrors.Profiles.Add(new SeFixCommonErrorsProfile
            {
                ProfileName = "Default",
                SelectedRules = new()
                {
                    nameof(FixEmptyLines),
                    nameof(FixOverlappingDisplayTimes),
                    nameof(FixLongDisplayTimes),
                    nameof(FixShortDisplayTimes),
                    nameof(FixShortGaps),
                    nameof(FixInvalidItalicTags),
                    nameof(FixUnneededSpaces),
                    nameof(FixMissingSpaces),
                    nameof(FixUnneededPeriods),
                },
            });
            Settings.Tools.FixCommonErrors.LastProfileName = "Default";
        }
    }

    private static string GetSeInfo()
    {
        try
        {
            return $"{Version} - {Environment.OSVersion} - {IntPtr.Size * 8}-bit";
        }
        catch
        {
            return string.Empty;
        }
    }

    internal static void UpdateLibSeSettings()
    {
        Configuration.Settings.General.FFmpegLocation = Settings.General.FfmpegPath;
        Configuration.Settings.General.UseTimeFormatHHMMSSFF = Settings.General.UseFrameMode;
        if (Settings.General.CurrentFrameRate > 0)
        {
            Configuration.Settings.General.CurrentFrameRate = Settings.General.CurrentFrameRate;
        }

        Configuration.Settings.Proxy.ProxyAddress = Settings.General.ProxyAddress ?? string.Empty;
        Configuration.Settings.Proxy.UserName = Settings.General.ProxyUserName ?? string.Empty;
        Configuration.Settings.Proxy.Domain = Settings.General.ProxyDomain ?? string.Empty;
        Configuration.Settings.Proxy.UseDefaultCredentials = Settings.General.ProxyUseDefaultCredentials;
        Configuration.Settings.Proxy.BypassList = Settings.General.ProxyBypassList ?? string.Empty;
        if (!string.IsNullOrEmpty(Settings.General.ProxyPassword))
        {
            Configuration.Settings.Proxy.EncodePassword(Settings.General.ProxyPassword);
        }
        else
        {
            Configuration.Settings.Proxy.Password = null;
        }

        Configuration.Settings.Tools.AutoBreakLineEndingEarly = Settings.Tools.AutoBreakLineEndingEarly;
        Configuration.Settings.Tools.AutoBreakCommaBreakEarly = Settings.Tools.AutoBreakCommaBreakEarly;
        Configuration.Settings.Tools.AutoBreakDashEarly = Settings.Tools.AutoBreakDashEarly;
        Configuration.Settings.Tools.AutoBreakUsePixelWidth = Settings.Tools.AutoBreakUsePixelWidth;
        Configuration.Settings.Tools.AutoBreakPreferBottomHeavy = Settings.Tools.AutoBreakPreferBottomHeavy;
        Configuration.Settings.Tools.AutoBreakPreferBottomPercent = Settings.Tools.AutoBreakPreferBottomPercent;
        Configuration.Settings.Tools.UseNoLineBreakAfter = Settings.Tools.UseNoLineBreakAfter;

        var stt = Settings.Tools.AudioToText;
        Configuration.Settings.Tools.WhisperChoice = stt.WhisperChoice;
        Configuration.Settings.Tools.WhisperLocation = stt.WhisperLocation;
        Configuration.Settings.Tools.WhisperCtranslate2Location = stt.WhisperCtranslate2Location;
        Configuration.Settings.Tools.WhisperXLocation = stt.WhisperXLocation;
        Configuration.Settings.Tools.WhisperStableTsLocation = stt.WhisperStableTsLocation;
        Configuration.Settings.Tools.WhisperCppModelLocation = stt.WhisperCppModelLocation;




        Configuration.Settings.Tools.AutoTranslateDelaySeconds = (int)Math.Round(Settings.AutoTranslate.RequestDelaySeconds, MidpointRounding.AwayFromZero);
        Configuration.Settings.Tools.AutoTranslateRetryCount = Math.Max(0, Settings.AutoTranslate.RetryCount);
        Configuration.Settings.Tools.AutoTranslateRetryDelaySeconds = Math.Max(0, Settings.AutoTranslate.RetryDelaySeconds);
        Configuration.Settings.Tools.AutoTranslateKeepMusicLines = Settings.AutoTranslate.KeepMusicLinesUntranslated;
        if (Settings.AutoTranslate.RequestMaxBytes > 0)
        {
            Configuration.Settings.Tools.AutoTranslateMaxBytes = (int)Math.Round(Settings.AutoTranslate.RequestMaxBytes, MidpointRounding.AwayFromZero);
        }

        // BeautifyTimeCodes profile: skip apply on a fresh install so libse's built-in
        // default-preset values stay intact. Once the user clicks OK in the profile editor,
        // Saved flips to true and the persisted profile takes over.
        if (Settings.BeautifyTimeCodes.Saved)
        {
            Settings.BeautifyTimeCodes.ApplyTo(Configuration.Settings.BeautifyTimeCodes);
        }


        Configuration.Settings.Tools.MusicSymbol = Settings.Tools.MusicSymbol;
        Configuration.Settings.Tools.MusicSymbolReplace = Settings.Tools.MusicSymbolReplace;

        var dc = Settings.File.DCinemaSmpte;
        var ss = Configuration.Settings.SubtitleSettings;

        // Ebu.Save reads these off the libse Configuration singleton, so a plain "Save" that
        // never opens the EBU save options dialog must still see the persisted choices. The
        // teletext box/double-height flags are deliberately NOT re-applied here: Ebu.LoadSubtitle
        // seeds them from the loaded file, and this sync runs after every SaveSettings - it would
        // clobber the file's flags. They are applied once at startup in LoadSettings instead.
        var ebu = Settings.File.EbuSaveOptions;
        ss.EbuStlJustificationCode = ebu.JustificationCode;
        ss.EbuStlMarginTop = ebu.MarginTop;
        ss.EbuStlMarginBottom = ebu.MarginBottom;
        ss.EbuStlNewLineRows = ebu.NewLineRows;

        ss.NVivoExportTenths = Settings.Formats.NVivoExportTenths;
        ss.WebVttUseXTimestampMap = Settings.Formats.WebVttUseXTimestampMap;
        ss.WebVttUseMultipleXTimestampMap = Settings.Formats.WebVttUseMultipleXTimestampMap;
        ss.WebVttMergeLinesWithSameText = Settings.Formats.WebVttMergeLinesWithSameText;
        ss.WebVttMergeCuesWithIdenticalTimeCodes = Settings.Formats.WebVttMergeCuesWithIdenticalTimeCodes;
        ss.WebVttDoNoMergeTags = Settings.Formats.WebVttDoNoMergeTags;
        ss.WebVttCueAn1 = Settings.Formats.WebVttCueAn1 ?? string.Empty;
        ss.WebVttCueAn2 = Settings.Formats.WebVttCueAn2 ?? string.Empty;
        ss.WebVttCueAn3 = Settings.Formats.WebVttCueAn3 ?? string.Empty;
        ss.WebVttCueAn4 = Settings.Formats.WebVttCueAn4 ?? string.Empty;
        ss.WebVttCueAn5 = Settings.Formats.WebVttCueAn5 ?? string.Empty;
        ss.WebVttCueAn6 = Settings.Formats.WebVttCueAn6 ?? string.Empty;
        ss.WebVttCueAn7 = Settings.Formats.WebVttCueAn7 ?? string.Empty;
        ss.WebVttCueAn8 = Settings.Formats.WebVttCueAn8 ?? string.Empty;
        ss.WebVttCueAn9 = Settings.Formats.WebVttCueAn9 ?? string.Empty;
        ss.TimedText10TimeCodeFormat = Settings.Formats.TimedText10TimeCodeFormat;
        ss.TimedText10FileExtension = Settings.Formats.TimedText10FileExtension;
        ss.TimedTextItunesTopOrigin = Settings.Formats.TimedTextItunesTopOrigin;
        ss.TimedTextItunesTopExtent = Settings.Formats.TimedTextItunesTopExtent;
        ss.TimedTextItunesBottomOrigin = Settings.Formats.TimedTextItunesBottomOrigin;
        ss.TimedTextItunesBottomExtent = Settings.Formats.TimedTextItunesBottomExtent;
        ss.TimedTextItunesTimeCodeFormat = Settings.Formats.TimedTextItunesTimeCodeFormat;
        ss.TimedTextItunesStyleAttribute = Settings.Formats.TimedTextItunesStyleAttribute;
        ss.TimedTextItunesLanguage = Settings.Formats.TimedTextItunesLanguage ?? string.Empty;
        ss.TimedTextItunesDefaultColor = Settings.Formats.TimedTextItunesDefaultColor ?? "white";
        ss.TimedTextItunesDefaultStyle = Settings.Formats.TimedTextItunesDefaultStyle ?? string.Empty;
        ss.TimedTextItunesDefaultRegion = Settings.Formats.TimedTextItunesDefaultRegion ?? string.Empty;
        ss.TimedTextItunesHeaderTemplate = SeItunesTimedTextPreset.LoadHeaderTemplate(Settings.Formats);
        ss.TimedTextImsc11TimeCodeFormat = Settings.Formats.TimedTextImsc11TimeCodeFormat;
        ss.TimedTextImsc11FileExtension = Settings.Formats.TimedTextImsc11FileExtension;

        ss.DCinemaAutoGenerateSubtitleId = dc.DCinemaAutoGenerateSubtitleId;
        ss.DCinemaFontSize = dc.DCinemaFontSize;
        ss.DCinemaBottomMargin = dc.DCinemaBottomMargin;
        ss.DCinemaFadeUpTime = dc.DCinemaFadeUpTime;
        ss.DCinemaFadeDownTime = dc.DCinemaFadeDownTime;
        Configuration.Settings.Tools.RememberUseAlwaysList = Settings.Tools.SpellCheckRememberUseAlwaysList;
        Configuration.Settings.Tools.FixShortDisplayTimesAllowMoveStartTime = Settings.Tools.FixShortDisplayTimesAllowMoveStartTime;
    }

    /// <summary>
    /// The "current D-Cinema file" values, applied at startup only. Same reason as the EBU
    /// teletext flags above: DCinemaSmpte2007/2010/2014.LoadSubtitle seeds every one of these from
    /// the opened file, so re-applying the persisted defaults after every SaveSettings (any dialog
    /// OK) threw away the reel number, rates and start time of the file the user has open. The
    /// D-Cinema properties dialogs push their own values through
    /// MainViewModel.CopyCurrentDCinemaSettingsFromSe instead.
    /// </summary>
    private static void ApplyStartupOnlyDCinemaSettings()
    {
        var dc = Settings.File.DCinemaSmpte;
        var ss = Configuration.Settings.SubtitleSettings;

        ss.CurrentDCinemaSubtitleId = dc.CurrentDCinemaSubtitleId;
        ss.CurrentDCinemaMovieTitle = dc.CurrentDCinemaMovieTitle;
        ss.CurrentDCinemaAnnotation = dc.CurrentDCinemaAnnotation;
        ss.CurrentDCinemaReelNumber = dc.CurrentDCinemaReelNumber;
        ss.CurrentDCinemaIssueDate = dc.CurrentDCinemaIssueDate;
        ss.CurrentDCinemaLanguage = dc.CurrentDCinemaLanguage;
        ss.CurrentDCinemaEditRate = dc.CurrentDCinemaEditRate;
        ss.CurrentDCinemaTimeCodeRate = dc.CurrentDCinemaTimeCodeRate;
        ss.CurrentDCinemaStartTime = dc.CurrentDCinemaStartTime;
        ss.CurrentDCinemaFontId = dc.CurrentDCinemaFontId;
        ss.CurrentDCinemaFontUri = dc.CurrentDCinemaFontUri;
        ss.CurrentDCinemaFontEffect = dc.CurrentDCinemaFontEffect;
        ss.CurrentDCinemaFontSize = dc.CurrentDCinemaFontSize;
        if (!string.IsNullOrEmpty(dc.CurrentDCinemaFontColor))
        {
            try { ss.CurrentDCinemaFontColor = dc.CurrentDCinemaFontColor.FromHex(); } catch { }
        }
        if (!string.IsNullOrEmpty(dc.CurrentDCinemaFontEffectColor))
        {
            try { ss.CurrentDCinemaFontEffectColor = dc.CurrentDCinemaFontEffectColor.FromHex(); } catch { }
        }
    }

    /// <summary>
    /// Copies the active rule profile's continuation style (incl. the custom-style fields and
    /// pause) from <see cref="Settings"/> into the libse <see cref="Configuration.Settings"/> that
    /// the fix/merge engines read. Without this the "Custom" continuation style falls back to
    /// libse defaults.
    /// </summary>
    public static void ApplyContinuationStyleToLibSe()
    {
        var g = Settings.General;

        if (Enum.TryParse<Core.Enums.ContinuationStyle>(g.ContinuationStyle, out var cs))
        {
            Configuration.Settings.General.ContinuationStyle = cs;
        }

        (g.CustomContinuationStyle ?? new CustomContinuationStyle()).ApplyToGeneralSettings(Configuration.Settings.General);
    }

    /// <summary>
    /// Copies every rule in <paramref name="profile"/> into the general settings; callers still
    /// need to run the libse bridge afterwards. Kept in one place because the profile picker used
    /// to apply the fields inline and quietly dropped the two duration limits.
    /// </summary>
    public static void ApplyRuleProfile(RulesProfile profile)
    {
        var g = Settings.General;

        g.CurrentProfile = profile.Name;
        g.SubtitleLineMaximumLength = profile.SubtitleLineMaximumLength;
        g.SubtitleMaximumCharactersPerSeconds = (double)profile.SubtitleMaximumCharactersPerSeconds;
        g.SubtitleOptimalCharactersPerSeconds = (double)profile.SubtitleOptimalCharactersPerSeconds;
        g.SubtitleMaximumWordsPerMinute = (double)profile.SubtitleMaximumWordsPerMinute;
        g.SubtitleMinimumDisplayMilliseconds = profile.SubtitleMinimumDisplayMilliseconds;
        g.SubtitleMaximumDisplayMilliseconds = profile.SubtitleMaximumDisplayMilliseconds;
        g.MinimumBetweenLines.Milliseconds = profile.MinimumMillisecondsBetweenLines;
        g.MinimumBetweenLines.Frames = profile.GetMinimumFramesBetweenLines();
        g.MaxNumberOfLines = profile.MaxNumberOfLines;
        g.UnbreakLinesShorterThan = profile.MergeLinesShorterThan;
        g.DialogStyle = profile.DialogStyle.ToString();
        g.ContinuationStyle = profile.ContinuationStyle.ToString();
        g.CpsLineLengthStrategy = profile.CpsLineLengthStrategy;
        g.CustomContinuationStyle = new CustomContinuationStyle(profile.CustomContinuationStyle);
    }

    /// <summary>
    /// The minimum gap is kept both in milliseconds and in frames, and the time code mode picks
    /// which one is used. When the mode changes, the new mode's value is recalculated from the
    /// old one - for the active rules and for every rule profile.
    /// </summary>
    public static void RecalculateMinimumGapForTimeCodeMode(bool frameMode)
    {
        var g = Settings.General;
        g.MinimumBetweenLines.RecalculateForTimeCodeMode(frameMode);
        foreach (var profile in g.Profiles)
        {
            profile.RecalculateMinimumGapForTimeCodeMode(frameMode);
        }
    }

    /// <summary>
    /// Pushes the rule settings into libse's Configuration, which is what the fix/merge engines
    /// and the duration helpers read. Sits next to <see cref="ApplyRuleProfile"/> so the two
    /// field lists stay in step - the duration limits were missing here for the same reason.
    /// </summary>
    public static void ApplyRuleSettingsToLibSe()
    {
        var g = Settings.General;
        var libSe = Configuration.Settings.General;

        libSe.SubtitleLineMaximumLength = g.SubtitleLineMaximumLength;
        libSe.SubtitleMaximumCharactersPerSeconds = g.SubtitleMaximumCharactersPerSeconds;
        libSe.SubtitleOptimalCharactersPerSeconds = g.SubtitleOptimalCharactersPerSeconds;
        libSe.SubtitleMaximumWordsPerMinute = g.SubtitleMaximumWordsPerMinute;
        libSe.SubtitleMinimumDisplayMilliseconds = g.SubtitleMinimumDisplayMilliseconds;
        libSe.SubtitleMaximumDisplayMilliseconds = g.SubtitleMaximumDisplayMilliseconds;
        libSe.MinimumMillisecondsBetweenLines = g.MinimumBetweenLines.GetMilliseconds();
        libSe.MaxNumberOfLines = g.MaxNumberOfLines;
        libSe.MergeLinesShorterThan = g.UnbreakLinesShorterThan;
        libSe.CpsLineLengthStrategy = g.CpsLineLengthStrategy;
        CalcFactory.SetIgnoreTagsPattern(g.CpsLineLengthIgnoreTagsRegex);

        if (Enum.TryParse<Core.Enums.DialogType>(g.DialogStyle, out var dt))
        {
            libSe.DialogStyle = dt;
        }

        ApplyContinuationStyleToLibSe();
    }

    public static string GetErrorLogFilePath()
    {
        return Path.Combine(DataFolder, "error-log.txt");
    }

    public static string GetToolsLogFilePath()
    {
        return Path.Combine(DataFolder, "tools-log.txt");
    }

    public static void WriteToolsLog(string log)
    {
        WriteToolsLog(log, false);
    }

    /// <summary>
    /// Writes an entry to the tools log. When <paramref name="force"/> is true the entry is written
    /// even if the "write tools log" setting is off — use this for hard-failure diagnostics (e.g. an
    /// engine produced output that could not be parsed) that must be available for a bug report.
    /// </summary>
    public static void WriteToolsLog(string log, bool force)
    {
        if (!force && !Settings.Tools.WriteToolsLog)
        {
            return;
        }

        try
        {
            var filePath = GetToolsLogFilePath();
            using var writer = new StreamWriter(filePath, true, Encoding.UTF8);
            writer.WriteLine("-----------------------------------------------------------------------------");
            writer.WriteLine($"Date: {DateTime.Now.ToString(CultureInfo.InvariantCulture)}");
            writer.WriteLine($"SE: {GetSeInfo()}");
            writer.WriteLine(log);
            writer.WriteLine();
        }
        catch
        {
            // ignore
        }
    }

    public static void LogError(Exception exception)
    {
        // ToString() includes the inner exceptions - a window created via reflection otherwise
        // only logs "Exception has been thrown by the target of an invocation" (#15562).
        LogError(exception.ToString());
    }

    public static void LogError(Exception exception, string message)
    {
        LogError(message + Environment.NewLine + exception);
    }

    private static readonly ErrorLogThrottle ErrorThrottle = new();

    public static void LogError(string error)
    {
        try
        {
            // An error raised from a timer repeats at 6-60 Hz - see ErrorLogThrottle.
            if (!ErrorThrottle.ShouldLog(error, Environment.TickCount64, out var suppressedBefore, out var isLastInWindow))
            {
                return;
            }

            var filePath = GetErrorLogFilePath();
            using var writer = new StreamWriter(filePath, true, Encoding.UTF8);
            writer.WriteLine("-----------------------------------------------------------------------------");
            writer.WriteLine($"Date: {DateTime.Now.ToString(CultureInfo.InvariantCulture)}");
            writer.WriteLine($"SE: {GetSeInfo()}");
            writer.WriteLine(error);
            if (suppressedBefore > 0)
            {
                writer.WriteLine($"(This error occurred {suppressedBefore.ToString(CultureInfo.InvariantCulture)} more times since it was last logged)");
            }

            if (isLastInWindow)
            {
                writer.WriteLine($"(Logged {ErrorLogThrottle.MaxEntriesPerWindow} times within a minute - for the rest of that minute identical errors are only counted)");
            }

            writer.WriteLine();
        }
        catch
        {
            // ignore
        }
    }
}
