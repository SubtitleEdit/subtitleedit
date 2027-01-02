using System.Text.RegularExpressions;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Interfaces;

namespace Nikse.SubtitleEdit.Core.Forms.FixCommonErrors
{
    public class FixHyphensRemoveDashSingleLine : IFixCommonError
    {
        public static class Language
        {
            public static string RemoveHyphensSingleLine { get; set; } = "Remove dialog dashes in single lines";
        }

        public void Fix(Subtitle subtitle, IFixCallbacks callbacks)
        {
            var noSpace = callbacks.OriginalDialogWithoutSpace ?? DialogDashStyle.UsesNoSpace(subtitle);
            var iFixes = 0;
            for (var i = 0; i < subtitle.Paragraphs.Count; i++)
            {
                var p = subtitle.Paragraphs[i];
                if (Helper.IsOneSentence(p.Text) && !IsDialogInOneLine(p.Text, callbacks.Language) && callbacks.AllowFix(p, Language.RemoveHyphensSingleLine))
                {
                    var oldText = p.Text;
                    var text = Helper.FixHyphensRemoveForSingleLine(subtitle, p.Text, i, noSpace);
                    if (text != oldText)
                    {
                        p.Text = text;
                        iFixes++;
                        callbacks.AddFixToListView(p, Language.RemoveHyphensSingleLine, oldText, p.Text);
                    }
                }
            }
            callbacks.UpdateFixStatus(iFixes, Language.RemoveHyphensSingleLine);
        }

        private static readonly Regex DialogDashRegex = new Regex("-.*[/?/.!]-[A-Z]", RegexOptions.Compiled);
        private static readonly Regex DialogDashItalicRegex = new Regex("-.*[/?/.!]<i>-[A-Z]", RegexOptions.Compiled);

        private static readonly Regex ArabicDialogDashRegex = new Regex(@"-.*[?؟.!]-\p{L}", RegexOptions.Compiled);

        private static bool IsDialogInOneLine(string text, string language)
        {
            if (Utilities.CountTagInText(text, '-') == 1)
            {
                return false;
            }

            if (language == "ar")
            {
                var plain = HtmlUtil.RemoveHtmlTags(text, true);
                return RemoveDialogFirstLineInNonDialogs.StartsSentenceWithDash(plain) ||
                       ArabicDialogDashRegex.IsMatch(plain.RemoveChar(' '));
            }

            var textNoSpace = text.RemoveChar(' ');
            return DialogDashRegex.IsMatch(textNoSpace) || DialogDashItalicRegex.IsMatch(textNoSpace);
        }
    }
}
