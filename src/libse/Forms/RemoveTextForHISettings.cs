using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Dictionaries;
using System;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Core.Forms
{
    public class RemoveTextForHISettings
    {
        public bool OnlyIfInSeparateLine { get; set; }
        public bool RemoveIfAllUppercase { get; set; }
        public List<string> UppercaseWhitelist { get; set; }
        public bool RemoveTextBeforeColon { get; set; }
        public bool RemoveTextBeforeColonOnlyUppercase { get; set; }
        public bool ColonSeparateLine { get; set; }
        public bool RemoveWhereContains { get; set; }
        public List<string> RemoveIfTextContains { get; set; }
        public bool RemoveTextBetweenCustomTags { get; set; }
        public bool RemoveInterjections { get; set; }
        public bool RemoveInterjectionsOnlySeparateLine { get; set; }
        public bool RemoveTextBetweenSquares { get; set; }
        public bool RemoveTextBetweenBrackets { get; set; }
        public bool RemoveTextBetweenQuestionMarks { get; set; }
        public bool RemoveTextBetweenParentheses { get; set; }
        public bool RemoveIfOnlyMusicSymbols { get; set; }
        public string CustomStart { get; set; }
        public string CustomEnd { get; set; }
        public NameList NameList { get; set; }

        public RemoveTextForHISettings(Subtitle subtitle)
            : this(LoadNameList(subtitle))
        {
        }

        /// <summary>
        /// Settings with a name list the caller already has - the one the subtitle constructor
        /// would load (see <see cref="LoadNameList"/>). Lets a preview that is regenerated per
        /// option change skip the language detection and the names.xml parse each time.
        /// </summary>
        public RemoveTextForHISettings(NameList nameList)
        {
            OnlyIfInSeparateLine = Configuration.Settings.RemoveTextForHearingImpaired.RemoveTextBetweenOnlySeparateLines;
            RemoveIfAllUppercase = Configuration.Settings.RemoveTextForHearingImpaired.RemoveIfAllUppercase;
            var uppercaseWhitelistItems = (Configuration.Settings.RemoveTextForHearingImpaired.RemoveIfAllUppercaseWhitelist ?? string.Empty).Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            UppercaseWhitelist = new List<string>(uppercaseWhitelistItems.Length);
            foreach (var item in uppercaseWhitelistItems)
            {
                UppercaseWhitelist.Add(item.Trim());
            }
            RemoveTextBeforeColon = Configuration.Settings.RemoveTextForHearingImpaired.RemoveTextBeforeColon;
            RemoveTextBeforeColonOnlyUppercase = Configuration.Settings.RemoveTextForHearingImpaired.RemoveTextBeforeColonOnlyIfUppercase;
            ColonSeparateLine = Configuration.Settings.RemoveTextForHearingImpaired.RemoveTextBeforeColonOnlyOnSeparateLine;
            RemoveWhereContains = Configuration.Settings.RemoveTextForHearingImpaired.RemoveIfContains;
            var removeIfContainsItems = Configuration.Settings.RemoveTextForHearingImpaired.RemoveIfContainsText.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            RemoveIfTextContains = new List<string>(removeIfContainsItems.Length);
            foreach (var item in removeIfContainsItems)
            {
                RemoveIfTextContains.Add(item.Trim());
            }
            RemoveTextBetweenCustomTags = Configuration.Settings.RemoveTextForHearingImpaired.RemoveTextBetweenCustom;
            RemoveInterjections = Configuration.Settings.RemoveTextForHearingImpaired.RemoveInterjections;
            RemoveInterjectionsOnlySeparateLine = Configuration.Settings.RemoveTextForHearingImpaired.RemoveInterjectionsOnlyOnSeparateLine;
            RemoveTextBetweenSquares = Configuration.Settings.RemoveTextForHearingImpaired.RemoveTextBetweenBrackets;
            RemoveTextBetweenBrackets = Configuration.Settings.RemoveTextForHearingImpaired.RemoveTextBetweenCurlyBrackets;
            RemoveTextBetweenQuestionMarks = Configuration.Settings.RemoveTextForHearingImpaired.RemoveTextBetweenQuestionMarks;
            RemoveTextBetweenParentheses = Configuration.Settings.RemoveTextForHearingImpaired.RemoveTextBetweenParentheses;
            RemoveIfOnlyMusicSymbols = Configuration.Settings.RemoveTextForHearingImpaired.RemoveIfOnlyMusicSymbols;
            CustomStart = Configuration.Settings.RemoveTextForHearingImpaired.RemoveTextBetweenCustomBefore;
            CustomEnd = Configuration.Settings.RemoveTextForHearingImpaired.RemoveTextBetweenCustomAfter;
            NameList = nameList;
        }

        /// <summary>The name list for the subtitle's auto-detected language.</summary>
        public static NameList LoadNameList(Subtitle subtitle)
        {
            var languageName = LanguageAutoDetect.AutoDetectGoogleLanguage(subtitle);
            return new NameList(Configuration.DictionariesDirectory, languageName, false, string.Empty);
        }

    }
}
