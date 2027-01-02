using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

public partial class SpeechToTextAdvancedViewModel : ObservableObject
{
    [ObservableProperty] private string _parameters;
    [ObservableProperty] private string _helpText;
    [ObservableProperty] private string _parameterWarning = string.Empty;
    [ObservableProperty] private bool _hasParameterWarning;
    [ObservableProperty] private bool _isWhisperCppVisible;
    [ObservableProperty] private bool _isWhisperXxlVisible;
    [ObservableProperty] private bool _isWhisperCTranslate2Visible;
    [ObservableProperty] private bool _isCrispAsrVisible;
    [ObservableProperty] private bool _isWordLevelCppActive;
    [ObservableProperty] private bool _isVadCppActive;
    [ObservableProperty] private bool _isVadCTranslate2Active;
    [ObservableProperty] private bool _isHighlightWordsCTranslate2Active;
    [ObservableProperty] private bool _isVadCrispAsrActive;
    [ObservableProperty] private bool _isHighlightWordsCrispAsrActive;
    [ObservableProperty] private bool _isSingleWordsCrispAsrActive;

    public Window? Window { get; set; }
    public List<ISpeechToTextEngine> Engines { get; set; }
    public ISpeechToTextEngine? SelectedEngine { get; set; }

    /// <summary>The main window's "VAD" choice, which the Crisp ASR "Enable VAD" button puts in.</summary>
    public string VadChoice { get; set; } = CrispAsrVadModel.Automatic;

    public bool OkPressed { get; private set; }

    public SpeechToTextAdvancedViewModel()
    {
        Parameters = string.Empty;
        HelpText = string.Empty;
        Engines = new List<ISpeechToTextEngine>();
    }

    private void RefreshVadCpp(ISpeechToTextEngine engine)
    {
        IsWhisperCppVisible = engine.Name == WhisperEngineCpp.StaticName;
        IsWhisperXxlVisible = engine.Name == WhisperEnginePurfviewFasterWhisperXxl.StaticName;
        IsWhisperCTranslate2Visible = engine.Name == WhisperEngineCTranslate2.StaticName;
        IsCrispAsrVisible = engine is ICrispAsrEngine;
        SelectedEngine = Engines.FirstOrDefault(p => p.Name == engine.Name);
    }

    [RelayCommand]
    private async Task EngineClicked(ISpeechToTextEngine engine)
    {
        var helpText = await engine.GetHelpText();
        HelpText = engine.Name + Environment.NewLine + Environment.NewLine + helpText;
        RefreshVadCpp(engine);
        SelectedEngine = Engines.FirstOrDefault(p => p.Name == engine.Name);
        Parameters = engine.CommandLineParameter;
        UpdateParameterWarning();
    }

    [RelayCommand]
    private void EnableVadCpp()
    {
        if (IsVadCppActive)
        {
            Parameters = RemoveParameters(VadRegex);
            return;
        }

        var fileName = GetVadCppFile();
        if (string.IsNullOrEmpty(fileName))
        {
            // No Silero model to point at, so the box is left alone - but the button has
            // already drawn itself pressed. Announce the unchanged "off" so the one-way
            // binding pushes the button back out.
            OnPropertyChanged(nameof(IsVadCppActive));
            return;
        }

        Parameters = AddParameters(VadRegex, $"--vad --vad-model \"{fileName}\"");
    }

    // Both are switches, not key/value pairs - whisper-cli parses a following "true" as an
    // input file name and then bails out with "input file not found 'true'".
    private const string WordLevelCppParameters = "-owts -ojf";

    // What comes off again when the button is pressed off: the pair it puts on.
    private static readonly Regex WordLevelCppRegex = new(
        @"(?:^|\s)(-owts|--output-words|-ojf|--output-json-full)(?=\s|$)",
        RegexOptions.Compiled);

    // What counts as "on": the karaoke word output alone. -ojf only asks for a fuller JSON
    // file and says nothing about word level, so it must not light the button by itself.
    private static readonly Regex WordLevelCppDetectRegex = new(
        @"(?:^|\s)(-owts|--output-words)(?=\s|$)",
        RegexOptions.Compiled);

    private static readonly Regex VadRegex = new(
        @"(?:^|\s)(--vad-model\s+""[^""]+""|--vad-model\s+\S+|-vm\s+""[^""]+""|-vm\s+\S+|--vad)(?=\s|$)",
        RegexOptions.Compiled);

    // A model path on its own does nothing - only the --vad switch itself turns VAD on.
    private static readonly Regex VadDetectRegex = new(
        @"(?:^|\s)--vad(?=\s|$)",
        RegexOptions.Compiled);

    private static readonly Regex VadCTranslate2Regex = new(
        @"(?:^|\s)--vad_filter\s+\S+(?=\s|$)",
        RegexOptions.Compiled);

    // "--vad_filter False" is the filter switched off, not on.
    private static readonly Regex VadCTranslate2DetectRegex = new(
        @"(?:^|\s)--vad_filter\s+(?i:true|1)(?=\s|$)",
        RegexOptions.Compiled);

    private static readonly Regex HighlightWordsCTranslate2Regex = new(
        @"(?:^|\s)(--highlight_words\s+\S+|--word_timestamps\s+\S+)(?=\s|$)",
        RegexOptions.Compiled);

    // Word timestamps on their own are just timings - only asking for the words to be
    // highlighted, and asking for it in earnest, means the button is on.
    private static readonly Regex HighlightWordsCTranslate2DetectRegex = new(
        @"(?:^|\s)--highlight_words\s+(?i:true|1)(?=\s|$)",
        RegexOptions.Compiled);

    private static readonly Regex HighlightWordsCrispAsrRegex = new(
        @"(?:^|\s)(-ml\s+\S+|--max-len\s+\S+|-sow|--split-on-word)(?=\s|$)",
        RegexOptions.Compiled);

    private static readonly Regex HighlightWordsCrispAsrConflictRegex = new(
        @"(?:^|\s)(-ml\s+\S+|--max-len\s+\S+|-sow|--split-on-word|--split-on-punct|-sp|--se-single-words)(?=\s|$)",
        RegexOptions.Compiled);

    // "Single words" puts on the same one-word switches as "Highlight word" plus Subtitle Edit's
    // own marker, so pressing it off takes all three off again.
    private static readonly Regex SingleWordsCrispAsrRegex = new(
        @"(?:^|\s)(-ml\s+\S+|--max-len\s+\S+|-sow|--split-on-word|--se-single-words)(?=\s|$)",
        RegexOptions.Compiled);

    private string RemoveParameters(Regex regex)
    {
        return regex.Replace(Parameters ?? string.Empty, string.Empty).Trim();
    }

    private string AddParameters(Regex regex, string parameters)
    {
        return AddParameters(regex, parameters, Parameters ?? string.Empty);
    }

    private static string AddParameters(Regex regex, string parameters, string current)
    {
        var existing = regex.Replace(current, string.Empty).Trim();
        return string.IsNullOrWhiteSpace(existing) ? parameters : existing + " " + parameters;
    }

    // Every toggle reads its state back out of the parameter text, so typing in the box by
    // hand or switching engine leaves the buttons showing what is actually set.
    partial void OnParametersChanged(string value)
    {
        UpdateParameterWarning();
        var text = value ?? string.Empty;
        IsWordLevelCppActive = WordLevelCppDetectRegex.IsMatch(text);
        IsVadCppActive = VadDetectRegex.IsMatch(text);
        IsVadCrispAsrActive = IsVadCppActive;
        IsVadCTranslate2Active = VadCTranslate2DetectRegex.IsMatch(text);
        IsHighlightWordsCTranslate2Active = HighlightWordsCTranslate2DetectRegex.IsMatch(text);
        IsHighlightWordsCrispAsrActive = CrispAsrHighlightWords.IsActive(text);
        IsSingleWordsCrispAsrActive = CrispAsrHighlightWords.IsSingleWordsActive(text);
    }

    [RelayCommand]
    private void EnableWordLevelCpp()
    {
        // A press used to overwrite the parameter box and there was no way to press it back
        // off again, so word-level output stayed on for every later transcription.
        Parameters = IsWordLevelCppActive
            ? RemoveParameters(WordLevelCppRegex)
            : AddParameters(WordLevelCppRegex, WordLevelCppParameters);
    }

    [RelayCommand]
    private void WhisperXxlSettingStandard()
    {
        Parameters = "--standard";
    }

    [RelayCommand]
    private void WhisperXxlSettingStandardAsia()
    {
        Parameters = "--standard_asia";
    }

    [RelayCommand]
    private void WhisperXxlSettingSentence()
    {
        Parameters = "--sentence";
    }

    [RelayCommand]
    private void WhisperXxlSettingOneWord()
    {
        Parameters = "--one_word 2";
    }

    [RelayCommand]
    private void WhisperXxlSettingHighLightWord()
    {
        Parameters = "--highlight_words true --max_line_width 43 --max_line_count 2";
    }

    [RelayCommand]
    private void WhisperCTranslate2HighLightWord()
    {
        if (IsHighlightWordsCTranslate2Active)
        {
            Parameters = RemoveParameters(HighlightWordsCTranslate2Regex);
            return;
        }

        // This button has always switched the VAD filter on together with highlighting.
        var withVad = AddParameters(VadCTranslate2Regex, "--vad_filter True");

        Parameters = AddParameters(
            HighlightWordsCTranslate2Regex,
            "--highlight_words True --word_timestamps True",
            withVad);
    }

    [RelayCommand]
    private void EnableVadCTranslate2()
    {
        Parameters = IsVadCTranslate2Active
            ? RemoveParameters(VadCTranslate2Regex)
            : AddParameters(VadCTranslate2Regex, "--vad_filter True");
    }

    [RelayCommand]
    private void EnableVadCrispAsr()
    {
        if (IsVadCrispAsrActive)
        {
            Parameters = RemoveParameters(VadRegex);
            return;
        }

        Parameters = AddParameters(VadRegex, GetVadCrispAsrArguments());
    }

    private string GetVadCrispAsrArguments()
    {
        var option = CrispAsrVadModel.Get(VadChoice);
        if (option.Choice is CrispAsrVadModel.Automatic or CrispAsrVadModel.Off)
        {
            option = CrispAsrVadModel.Get(CrispAsrVadModel.Silero);
        }

        if (option.Choice == CrispAsrVadModel.Silero || SelectedEngine is not ICrispAsrEngine)
        {
            var fileName = GetVadCrispAsrFile();
            return string.IsNullOrEmpty(fileName)
                ? "--vad"
                : CrispAsrVadModel.BuildArguments(fileName);
        }

        // A model that is not downloaded yet goes in by the path SE downloads it to, so the run
        // still offers the download (a bare name skipped it and crispasr fetched its own copy).
        var modelPath = CrispAsrVadModel.GetModelPath(option, SelectedEngine)
                        ?? (option.FileName != null ? SelectedEngine.GetModelForCmdLine(option.FileName) : null);
        return modelPath == null
            ? $"--vad --vad-model {option.Choice}"
            : CrispAsrVadModel.BuildArguments(modelPath);
    }

    [RelayCommand]
    private void EnableHighlightWordsCrispAsr()
    {
        if (IsHighlightWordsCrispAsrActive)
        {
            Parameters = RemoveParameters(HighlightWordsCrispAsrRegex);
            return;
        }

        // The length/split switches this turns on conflict with the "standard" ones, so those
        // are dropped as it goes on - but only its own switches come off again.
        Parameters = AddParameters(HighlightWordsCrispAsrConflictRegex, "-ml 1 -sow");
    }

    /// <summary>
    /// One word per cue with its own timing, nothing grouped or highlighted (#17518). Turns
    /// "Highlight word" off, as the two are different ways of using the same word cues.
    /// </summary>
    [RelayCommand]
    private void EnableSingleWordsCrispAsr()
    {
        if (IsSingleWordsCrispAsrActive)
        {
            Parameters = RemoveParameters(SingleWordsCrispAsrRegex);
            return;
        }

        Parameters = AddParameters(HighlightWordsCrispAsrConflictRegex, $"-ml 1 -sow {CrispAsrHighlightWords.SingleWordsSwitch}");
    }

    [RelayCommand]
    private void StandardCrispAsr()
    {
        Parameters = "--max-len 50 --split-on-punct";
    }

    private static string? GetVadCrispAsrFile()
    {
        return CrispAsrVadModel.FindSilero(Se.CrispAsrFolder);
    }

    private string? GetVadCppFile()
    {
        // Look in the SELECTED backend's own folder first. The Silero model is unpacked into
        // GetAndCreateWhisperFolder(), which is "CppCuBlas" or "CppVulkan" for those two
        // backends - so hard-coding "Cpp" meant the lookup returned null, EnableVadCpp took its
        // bail-out branch, and the toggle popped back out with no message. GetVadCrispAsrFile
        // below already resolves its engine's folder.
        var searchPaths = new List<string>();
        if (SelectedEngine is WhisperCppEngine whisperCppEngine)
        {
            var engineFolder = whisperCppEngine.GetAndCreateWhisperFolder();
            searchPaths.Add(Path.Combine(engineFolder, "Models"));
            searchPaths.Add(engineFolder);
        }

        searchPaths.Add(Path.Combine(Se.SpeechToTextFolder, "Cpp", "Models"));
        searchPaths.Add(Path.Combine(Se.SpeechToTextFolder, "Cpp"));

        foreach (var searchPath in searchPaths)
        {
            if (!Directory.Exists(searchPath))
            {
                continue;
            }

            var files = Directory.GetFiles(searchPath, "ggml-silero-v*.bin", SearchOption.TopDirectoryOnly);
            if (files.Length > 0)
            {
                return files.OrderByDescending(p => p).First();
            }
        }

        return null;
    }

    [RelayCommand]
    private void Ok()
    {
        if (SelectedEngine != null)
        {
            SelectedEngine.CommandLineParameter = Parameters;
            Se.SaveSettings();
        }

        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        Window?.Close();
    }

    internal void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "features/speech-to-text", "advanced-settings");


    partial void OnHelpTextChanged(string value) => UpdateParameterWarning();

    private void UpdateParameterWarning()
    {
        ParameterWarning = ValidateParametersAgainstHelp(Parameters, HelpText);
        HasParameterWarning = !string.IsNullOrEmpty(ParameterWarning);
    }

    public static string ValidateParametersAgainstHelp(string? parameters, string? helpText)
    {
        if (string.IsNullOrWhiteSpace(parameters) || string.IsNullOrWhiteSpace(helpText))
        {
            return string.Empty;
        }

        var known = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            [CrispAsrHighlightWords.SingleWordsSwitch] = false,
        };
        foreach (Match m in Regex.Matches(helpText, @"(?:^|\s|,)(--[A-Za-z0-9][A-Za-z0-9_-]*|-[A-Za-z0-9])((?:[ \t]?[=\t ])[^\r\n]*|)"))
        {
            var flag = m.Groups[1].Value;
            var rest = m.Groups[2].Value;
            var takes = Regex.IsMatch(
                rest,
                @"^(?:[ \t]*=[ \t]*|[ \t]+)(?:<[^>]+>|\{[^}\s,]+,[^}\s]+\}|\b[A-Z][A-Z0-9_]{1,}\b)",
                RegexOptions.CultureInvariant);
            known[flag] = known.TryGetValue(flag, out var ex) ? (ex || takes) : takes;
        }

        if (known.Count <= 1)
        {
            return string.Empty;
        }

        var toks = Regex.Matches(parameters, @"\x22[^\x22]*\x22|\x27[^\x27]*\x27|\S+").Select(m => m.Value).ToList();
        var w = new List<string>();
        for (var i = 0; i < toks.Count; i++)
        {
            var tok = toks[i];
            if (!tok.StartsWith("--", StringComparison.Ordinal) || tok.Length <= 2)
            {
                continue;
            }

            var eq = tok.IndexOf('=');
            var f = eq > 0 ? tok[..eq] : tok;
            if (!known.TryGetValue(f, out var tv))
            {
                w.Add(string.Format(Se.Language.General.UncommonUnknownOptionX, f));
                continue;
            }

            if (!tv && eq < 0 && i + 1 < toks.Count &&
                (toks[i + 1].Equals("true", StringComparison.OrdinalIgnoreCase) ||
                 toks[i + 1].Equals("false", StringComparison.OrdinalIgnoreCase)))
            {
                w.Add(string.Format(Se.Language.General.SwitchDoesNotTakeValueXY, f, toks[i + 1]));
            }
        }

        return string.Join(" | ", w.Distinct(StringComparer.Ordinal));
    }
}
