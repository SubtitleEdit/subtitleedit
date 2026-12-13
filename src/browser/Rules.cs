using System.Runtime.InteropServices.JavaScript;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Common.TextLengthCalculator;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;

public sealed partial class App
{
    private static readonly List<RulesProfile> Profiles = CreateProfiles();
    private static RulesProfile _rules = Profiles[0];
    private static ICalcLength _counter = new CalcAll();

    private static List<RulesProfile> CreateProfiles()
    {
        var profiles = new List<RulesProfile>
        {
            new()
            {
                Name = "Default", SubtitleLineMaximumLength = 43, MaxNumberOfLines = 2,
                SubtitleOptimalCharactersPerSeconds = 15, SubtitleMaximumCharactersPerSeconds = 25,
                SubtitleMaximumWordsPerMinute = 400, SubtitleMinimumDisplayMilliseconds = 1000,
                SubtitleMaximumDisplayMilliseconds = 8000, MinimumMillisecondsBetweenLines = 24
            }
        };
        SeGeneral.AddExtraProfiles(profiles);
        return profiles;
    }

    [JSExport]
    public static string[] ProfileNames() => Profiles.Select(p => p.Name).ToArray();

    [JSExport]
    public static double[] ProfileValues(int index)
    {
        var p = Profiles[index];
        return [p.SubtitleLineMaximumLength, p.MaxNumberOfLines, (double)p.SubtitleOptimalCharactersPerSeconds,
            (double)p.SubtitleMaximumCharactersPerSeconds, (double)p.SubtitleMaximumWordsPerMinute,
            p.SubtitleMinimumDisplayMilliseconds, p.SubtitleMaximumDisplayMilliseconds, p.MinimumMillisecondsBetweenLines];
    }

    [JSExport]
    public static void Configure(double[] values, int counter, int style, double amplitude)
    {
        _rules = new RulesProfile
        {
            SubtitleLineMaximumLength = (int)values[0], MaxNumberOfLines = (int)values[1],
            SubtitleOptimalCharactersPerSeconds = (decimal)values[2], SubtitleMaximumCharactersPerSeconds = (decimal)values[3],
            SubtitleMaximumWordsPerMinute = (decimal)values[4], SubtitleMinimumDisplayMilliseconds = (int)values[5],
            SubtitleMaximumDisplayMilliseconds = (int)values[6], MinimumMillisecondsBetweenLines = (int)values[7]
        };
        _counter = CalcFactory.Calculators[counter];
        Timeline.Amplitude = Math.Clamp(amplitude, 0.25, 8);
        Timeline.SetStyle((WaveformDrawStyle)style);
        if (_table != null)
        {
            _table.ItemsSource = null;
            _table.ItemsSource = Rows;
        }
    }

    private static double Cps(Cue cue) => (double)_counter.CountCharacters(cue.Text, true) * 1000 / (cue.End - cue.Start);

    private static string Problems(Cue cue)
    {
        var issues = new List<string>();
        var lines = cue.Text.Split('\n');
        var duration = cue.End - cue.Start;
        if (lines.Length > _rules.MaxNumberOfLines) issues.Add("Too many lines");
        if (lines.Any(line => _counter.CountCharacters(line, false) > _rules.SubtitleLineMaximumLength)) issues.Add("Line too long");
        if (duration < _rules.SubtitleMinimumDisplayMilliseconds) issues.Add("Too short");
        if (duration > _rules.SubtitleMaximumDisplayMilliseconds) issues.Add("Too long");
        if (Cps(cue) > (double)_rules.SubtitleMaximumCharactersPerSeconds) issues.Add("High CPS");
        var words = cue.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        if (words * 60000d / duration > (double)_rules.SubtitleMaximumWordsPerMinute) issues.Add("High WPM");
        if (cue.Number > 1 && cue.Number <= Rows.Count)
        {
            var gap = cue.Start - Rows[cue.Number - 2].End;
            if (gap < 0) issues.Add("Overlap");
            else if (gap < _rules.MinimumMillisecondsBetweenLines) issues.Add("Gap too short");
        }
        return string.Join(" · ", issues);
    }

    [JSExport]
    public static string Report(int index, string text)
    {
        if (index < 0 || index >= Rows.Count) return "";
        var cue = Rows[index] with { Text = text };
        return $"{Cps(cue):0.0} CPS · target {_rules.SubtitleOptimalCharactersPerSeconds:0.#} · {(cue.End - cue.Start) / 1000d:0.000} s";
    }

    [JSExport]
    public static string[] CheckRules() => Rows.Select(Problems).ToArray();
}
