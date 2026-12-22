using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Interfaces;
using System.Linq;

namespace Nikse.SubtitleEdit.Core.Forms.FixCommonErrors
{
    public class FixMarkup : IFixCommonError
    {
        public static class Language
        {
            public static string CorrectMarkup { get; set; } = "Correct markup";
        }

        public void Fix(Subtitle subtitle, IFixCallbacks callbacks)
        {
            var count = 0;
            foreach (var group in SubtitleMarkup.GetCorrections(subtitle).GroupBy(c => c.Group))
            {
                var action = group.Count() == 1
                    ? Language.CorrectMarkup
                    : FixActionKey.Create(Language.CorrectMarkup, $"markup-{subtitle.Paragraphs[group.Key].Id}");
                if (!group.All(c => callbacks.AllowFix(subtitle.Paragraphs[c.Index], action)))
                {
                    continue;
                }

                foreach (var correction in group)
                {
                    var paragraph = subtitle.Paragraphs[correction.Index];
                    var before = paragraph.Text;
                    paragraph.Text = correction.Text;
                    callbacks.AddFixToListView(paragraph, action, before, paragraph.Text);
                    count++;
                }
            }

            callbacks.UpdateFixStatus(count, Language.CorrectMarkup);
        }
    }
}
