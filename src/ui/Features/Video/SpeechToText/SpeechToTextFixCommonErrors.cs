using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Interfaces;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Tools.FixCommonErrors;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Dictionaries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

/// <summary>
/// Runs a saved "Fix common errors" profile on a transcript as the last speech-to-text
/// post-processing step, so batch transcriptions don't need a second pass in Batch convert (#17520).
/// Same rule handling as Batch convert: canonical rule order, rules not applicable to the language
/// skipped, and up to three passes while the rules still change something.
/// </summary>
public class SpeechToTextFixCommonErrors : IFixCallbacks
{
    private const int MaxPasses = 3;

    private readonly INamesList _namesList;
    private int _fixCount;

    public SubtitleFormat Format { get; } = new SubRip();
    public Encoding Encoding { get; } = Encoding.UTF8;
    public bool? OriginalDialogWithoutSpace { get; private set; }
    public string Language { get; }

    private SpeechToTextFixCommonErrors(string language, INamesList namesList)
    {
        Language = language;
        _namesList = namesList;
    }

    /// <summary>
    /// Applies the named profile (empty/unknown name = last used FCE profile, then the first one)
    /// to the subtitle in place. Returns the number of fixes made.
    /// </summary>
    public static int Fix(Subtitle subtitle, string languageCode, string? profileName)
    {
        var selectedRuleNames = GetProfileRuleNames(profileName);
        if (selectedRuleNames.Count == 0 || subtitle.Paragraphs.Count == 0)
        {
            return 0;
        }

        // Load off the calling thread's synchronization context - PostProcess is synchronous and
        // may run on the UI thread, where blocking on an awaited continuation would deadlock.
        var namesList = new SeNamesList();
        Task.Run(() => namesList.LoadAsync(Se.DictionariesFolder, languageCode)).GetAwaiter().GetResult();

        var fixer = new SpeechToTextFixCommonErrors(languageCode, namesList);
        return fixer.Run(subtitle, selectedRuleNames);
    }

    internal static HashSet<string> GetProfileRuleNames(string? profileName)
    {
        var profiles = Se.Settings.Tools.FixCommonErrors.Profiles;
        var profile =
            profiles.FirstOrDefault(p => !string.IsNullOrEmpty(profileName) && p.ProfileName == profileName) ??
            profiles.FirstOrDefault(p => p.ProfileName == Se.Settings.Tools.FixCommonErrors.LastProfileName) ??
            profiles.FirstOrDefault();

        return profile == null
            ? new HashSet<string>()
            : new HashSet<string>(profile.SelectedRules);
    }

    private int Run(Subtitle subtitle, HashSet<string> selectedRuleNames)
    {
        Se.ApplyContinuationStyleToLibSe();

        // Same line break normalization as the Fix common errors window - the rules split and
        // join lines on Environment.NewLine.
        foreach (var paragraph in subtitle.Paragraphs)
        {
            paragraph.Text = string.Join(Environment.NewLine, paragraph.Text.SplitToLines());
        }

        // MakeRules returns the rules in their canonical order (e.g. empty lines removed before
        // the timing fixes), which is the order they must run in.
        OriginalDialogWithoutSpace = Nikse.SubtitleEdit.Core.Forms.FixCommonErrors.DialogDashStyle.UsesNoSpace(subtitle);
        var rules = FixCommonErrorsViewModel.MakeRules()
            .Where(rule => selectedRuleNames.Contains(rule.FixCommonErrorFunctionName) &&
                           FixCommonErrorsViewModel.IsRuleApplicable(rule, Language))
            .ToList();

        var total = 0;
        for (var pass = 0; pass < MaxPasses; pass++)
        {
            _fixCount = 0;
            foreach (var rule in rules)
            {
                rule.GetFixCommonErrorFunction().Fix(subtitle, this);
            }

            total += _fixCount;
            if (_fixCount == 0)
            {
                break;
            }
        }

        subtitle.Renumber();
        return total;
    }

    public bool AllowFix(Paragraph p, string action) => true;

    public void AddFixToListView(Paragraph p, string action, string before, string after) => _fixCount++;

    public void AddFixToListView(Paragraph p, string action, string before, string after, bool isChecked) => _fixCount++;

    public void LogStatus(string sender, string message)
    {
    }

    public void LogStatus(string sender, string message, bool isImportant)
    {
    }

    public void UpdateFixStatus(int fixes, string message)
    {
    }

    public bool IsName(string candidate) => _namesList.IsName(candidate);

    public HashSet<string> GetAbbreviations() => _namesList.GetAbbreviations();

    public void AddToTotalErrors(int count)
    {
    }

    public void AddToDeleteIndices(int index)
    {
    }
}
