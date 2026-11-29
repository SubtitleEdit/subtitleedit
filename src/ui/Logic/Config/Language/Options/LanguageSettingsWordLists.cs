namespace Nikse.SubtitleEdit.Logic.Config.Language.Options;

public class LanguageSettingsWordLists
{
    public string Title { get; set; }
    public string AddName { get; set; }
    public string NameAndIgnoreList { get; set; }
    public string UserWords { get; set; }
    public string RemovedWords { get; set; }
    public string AddRemovedWord { get; set; }
    public string OcrFixList { get; set; }
    public string TranslationTargetLanguage { get; set; }
    public string TranslationSourceLanguage { get; set; }
    public string TranslationSourceCue { get; set; }
    public string TranslationReviewOnly { get; set; }
    public string TranslationRuleOutput { get; set; }
    public string TranslationRuleNote { get; set; }
    public string TranslationRules { get; set; }
    public string SaveTranslationRule { get; set; }
    public string UnableToAddItem { get; set; }
    public string UnableToRemoveItem { get; set; }
    public string RegexRulesDotDotDot { get; set; }
    public string DoNotBreakAfterListDotDotDot { get; set; }
    public string RegexRulesTitle { get; set; }
    public string RegexRulesDescription { get; set; }
    public string RegexRules { get; set; }
    public string ShowAllRules { get; set; }
    public string ShowEnabledRules { get; set; }
    public string ShowDisabledRules { get; set; }
    public string ShowMyRules { get; set; }
    public string ShowSpellCheckedRules { get; set; }
    public string SpellCheckWord { get; set; }
    public string SpellCheckWordHint { get; set; }
    public string SpellCheckBadge { get; set; }
    public string SpellCheckWordsX { get; set; }
    public string ApplyAllSkipsSpellChecked { get; set; }
    public string EnableShown { get; set; }
    public string DisableShown { get; set; }
    public string XOfYEnabled { get; set; }
    public string BuiltInRule { get; set; }
    public string MyRule { get; set; }
    public string Rule { get; set; }
    public string Pattern { get; set; }
    public string ValidPattern { get; set; }
    public string InvalidPatternX { get; set; }
    public string AddAsNewRule { get; set; }
    public string UpdateRule { get; set; }
    public string DeleteRule { get; set; }
    public string NewRule { get; set; }
    public string ImportRules { get; set; }
    public string ExportRules { get; set; }
    public string TranslationDictionaryFiles { get; set; }
    public string TranslationDictionaryJson { get; set; }
    public string ImportRulesReplaceQuestion { get; set; }
    public string ImportRulesWrongTargetX { get; set; }
    public string ImportRulesNoneFound { get; set; }
    public string ImportRulesXImported { get; set; }
    public string ImportRulesXImportedYSkipped { get; set; }
    public string ExportRulesNothing { get; set; }
    public string ExportRulesXExported { get; set; }
    public string BuiltInRulesCanOnlyBeDisabled { get; set; }
    public string RuleAlreadyExists { get; set; }
    public string Insert { get; set; }
    public string TestText { get; set; }
    public string TestTextPlaceholder { get; set; }
    public string Matches { get; set; }
    public string Result { get; set; }
    public string ApplyAllEnabledRules { get; set; }
    public string XMatches { get; set; }
    public string OneMatch { get; set; }
    public string NoMatches { get; set; }
    public string XRulesChangedText { get; set; }
    public string EnableRule { get; set; }
    public string DisableRule { get; set; }
    public string CopyPattern { get; set; }
    public string StartOfLine { get; set; }
    public string EndOfLine { get; set; }
    public string WordCharacter { get; set; }
    public string Optional { get; set; }
    public string Either { get; set; }
    public string CaptureGroup { get; set; }
    public string StraightQuote { get; set; }
    public string CaptureGroupReference { get; set; }
    public string WholeMatch { get; set; }

    public LanguageSettingsWordLists()
    {
        Title = "Word lists";
        AddName = "Add name";
        NameAndIgnoreList = "Name/ignore list";
        UserWords = "User word list";
        RemovedWords = "Removed from dictionary";
        AddRemovedWord = "Add removed word";
        OcrFixList = "OCR fix list";
        TranslationTargetLanguage = "Target language";
        TranslationSourceLanguage = "Source language";
        TranslationSourceCue = "Exact source cue";
        TranslationReviewOnly = "Suggest for review";
        TranslationRuleOutput = "Replacement or one suggestion per line";
        TranslationRuleNote = "Review note (optional)";
        TranslationRules = "Translation rules";
        SaveTranslationRule = "Save rule";
        UnableToAddItem = "Unable to add item, it probably already exists!";
        UnableToRemoveItem = "Unable to remove item!";
        RegexRulesDotDotDot = "Regex rules...";
        DoNotBreakAfterListDotDotDot = "Do-not-break-after list...";
        RegexRulesTitle = "OCR regex rules - {0}";
        RegexRulesDescription = "Regular expressions used by \"Fix common OCR errors\" in Fix common errors. Turn a rule off to stop it, or add your own.";
        RegexRules = "Rules";
        ShowAllRules = "All rules";
        ShowEnabledRules = "Enabled";
        ShowDisabledRules = "Disabled";
        ShowMyRules = "My rules";
        ShowSpellCheckedRules = "Spell-checked";
        SpellCheckWord = "Only if this word is spelled correctly (optional)";
        SpellCheckWordHint = "Leave empty to always replace. With a word such as $1, the replacement is only made when the dictionary knows that word.";
        SpellCheckBadge = "Spell check";
        SpellCheckWordsX = "Spell check: {0}";
        ApplyAllSkipsSpellChecked = "Spell-checked rules are not run here, as they need the dictionary.";
        EnableShown = "Enable shown";
        DisableShown = "Disable shown";
        XOfYEnabled = "{0:#,##0} of {1:#,##0} enabled";
        BuiltInRule = "Built-in";
        MyRule = "My rule";
        Rule = "Rule";
        Pattern = "Find (regular expression)";
        ValidPattern = "Valid pattern";
        InvalidPatternX = "Invalid pattern: {0}";
        AddAsNewRule = "Add as new rule";
        UpdateRule = "Update rule";
        DeleteRule = "Delete rule";
        NewRule = "New rule";
        ImportRules = "Import rules";
        ExportRules = "Export rules";
        TranslationDictionaryFiles = "Dictionary files";
        TranslationDictionaryJson = "Subtitle Edit dictionary (JSON)";
        ImportRulesReplaceQuestion = "Replace all rules for this target language?" + System.Environment.NewLine + System.Environment.NewLine + "No adds the imported rules to them.";
        ImportRulesWrongTargetX = "The file holds rules for {0}. Select that target language first.";
        ImportRulesNoneFound = "No rules found in the file.";
        ImportRulesXImported = "{0} rules imported";
        ImportRulesXImportedYSkipped = "{0} rules imported, {1} skipped: {2}";
        ExportRulesNothing = "There are no rules to export.";
        ExportRulesXExported = "{0} rules exported";
        BuiltInRulesCanOnlyBeDisabled = "Built-in rules can only be turned off - change the pattern and add it as your own rule.";
        RuleAlreadyExists = "A rule with this pattern already exists.";
        Insert = "Insert";
        TestText = "Test";
        TestTextPlaceholder = "Type or paste text to try the rule on...";
        Matches = "Matches";
        Result = "Result";
        ApplyAllEnabledRules = "Run all enabled rules";
        XMatches = "{0:#,##0} matches";
        OneMatch = "1 match";
        NoMatches = "No matches";
        XRulesChangedText = "{0:#,##0} rules changed the text";
        EnableRule = "Enable rule";
        DisableRule = "Disable rule";
        CopyPattern = "Copy pattern";
        StartOfLine = "Start of line (^)";
        EndOfLine = "End of line ($)";
        WordCharacter = "Word character (\\w)";
        Optional = "Optional (?)";
        Either = "Either/or (|)";
        CaptureGroup = "Capture group ((...))";
        StraightQuote = "Straight double quote (\\x22)";
        CaptureGroupReference = "Text of capture group 1 ($1)";
        WholeMatch = "Whole match ($&)";
    }
}
