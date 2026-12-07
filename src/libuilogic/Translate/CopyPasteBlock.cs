using Nikse.SubtitleEdit.Core.Common;

namespace Nikse.SubtitleEdit.UiLogic.Translate
{
    public class CopyPasteBlock
    {
        public string TargetText { get; set; } = string.Empty;
        public List<Paragraph> Paragraphs { get; set; } = new();
        public List<Formatting> Formattings { get; set; } = new();

        /// <summary>
        /// The text of each paragraph as it was put in <see cref="TargetText"/> (tags removed),
        /// used to line the translation up with the paragraphs when the line count differs.
        /// </summary>
        public List<string> SourceTexts { get; set; } = new();
    }
}
