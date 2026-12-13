using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.Common
{
    /// <summary>Language suffix of a subtitle file name, without directory or format extension.</summary>
    public sealed class SubtitleFileNameLanguage
    {
        private static readonly Regex Tag = new Regex(
            @"[._-](?<code>[a-z]{2,3})(?:[-_][a-z]{4})?(?:[-_](?:[a-z]{2}|[0-9]{3}))?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Flags = new Regex(@"(?:\.(?:forced|sdh|cc))+\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public string BaseName { get; }
        public string Separator { get; }
        public string Language { get; }
        public string TrailingFlags { get; }

        private SubtitleFileNameLanguage(string baseName, string separator, string language, string flags)
        {
            BaseName = baseName;
            Separator = separator;
            Language = language;
            TrailingFlags = flags;
        }

        private static Iso639Dash2LanguageCode FindLanguage(string code) =>
            Iso639Dash2LanguageCode.List.FirstOrDefault(l =>
                code.Equals(l.TwoLetterCode, StringComparison.OrdinalIgnoreCase) ||
                code.Equals(l.ThreeLetterCode, StringComparison.OrdinalIgnoreCase) ||
                code.Equals(l.BibliographicCode, StringComparison.OrdinalIgnoreCase));

        public static SubtitleFileNameLanguage Parse(string stem, bool includeEnglishNames = false)
        {
            var flags = Flags.Match(stem).Value;
            var name = stem.Substring(0, stem.Length - flags.Length);
            // Try the complete tag before interpreting a region like CA as a language.
            for (var match = Tag.Match(name); match.Success; match = Tag.Match(name, match.Index + 1))
            {
                var code = match.Groups["code"].Value;
                if (match.Index > 0 && FindLanguage(code) != null)
                {
                    return new SubtitleFileNameLanguage(name.Substring(0, match.Index), name.Substring(match.Index, 1),
                        name.Substring(match.Index + 1), flags);
                }
            }

            if (includeEnglishNames)
            {
                var dot = name.LastIndexOf('.');
                if (dot > 0 && Iso639Dash2LanguageCode.GetTwoLetterCodeFromEnglishName(name.Substring(dot + 1)).Length > 0)
                {
                    return new SubtitleFileNameLanguage(name.Substring(0, dot), ".", name.Substring(dot + 1), flags);
                }
            }

            return new SubtitleFileNameLanguage(name, ".", string.Empty, flags);
        }

        /// <summary>Keep an explicit target region or script. Infer the ISO form only for plain codes.</summary>
        public string ForTranslation(string target) => BaseName + TranslationSuffix(target);

        public string TranslationSuffix(string target)
        {
            var source = Language.Split('-', '_')[0];
            if (source.Length > 0 && (target.Length == 2 || target.Length == 3))
            {
                var language = FindLanguage(target);
                if (language != null)
                {
                    if (source.Length == 2 && language.TwoLetterCode.Length > 0)
                    {
                        target = language.TwoLetterCode;
                    }
                    else if (source.Length == 3)
                    {
                        // Shared codes (e.g. eng) give no hint, so default to terminology.
                        var bibliographic = Iso639Dash2LanguageCode.List.Any(l =>
                            l.BibliographicCode != l.ThreeLetterCode &&
                            source.Equals(l.BibliographicCode, StringComparison.OrdinalIgnoreCase));
                        target = bibliographic ? language.BibliographicCode : language.ThreeLetterCode;
                    }
                }
            }

            return Separator + target + TrailingFlags;
        }
    }
}
