using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats.Assa
{
    /// <summary>
    /// "Comment:" lines are never shown by a player. SSA can store them, other formats cannot.
    /// </summary>
    public class AssaCommentLinesTest
    {
        private static Subtitle Load(SubtitleFormat format)
        {
            var source = new Subtitle();
            source.Paragraphs.Add(new Paragraph("One", 1000, 2000));
            source.Paragraphs.Add(new Paragraph("A note", 3000, 4000) { IsComment = true });
            source.Paragraphs.Add(new Paragraph("Two", 5000, 6000));

            var subtitle = new Subtitle();
            format.LoadSubtitle(subtitle, format.ToText(source, "test").SplitToLines(), null);
            Assert.Equal(new[] { false, true, false }, subtitle.Paragraphs.Select(p => p.IsComment));
            return subtitle;
        }

        public static TheoryData<SubtitleFormat> Sources => new() { new AdvancedSubStationAlpha(), new SubStationAlpha() };

        [Theory]
        [MemberData(nameof(Sources))]
        public void ConvertToSubRipDropsCommentsAndLeavesNoGapInNumbers(SubtitleFormat source)
        {
            var subtitle = Load(source);

            source.RemoveNativeFormatting(subtitle, new SubRip());

            Assert.Equal(new[] { "One", "Two" }, subtitle.Paragraphs.Select(p => p.Text));
            Assert.Equal(new[] { 1, 2 }, subtitle.Paragraphs.Select(p => p.Number));
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void ConvertToSubRipKeepsStartNumber(SubtitleFormat source)
        {
            var subtitle = Load(source);
            subtitle.Renumber(10);

            source.RemoveNativeFormatting(subtitle, new SubRip());

            Assert.Equal(new[] { 10, 11 }, subtitle.Paragraphs.Select(p => p.Number));
        }

        [Theory]
        [InlineData("A note")]
        [InlineData(@"{\p1}m 0 0 l 10 10{\p0}")]
        public void ConvertAssaToSsaKeepsComments(string comment)
        {
            var assa = new AdvancedSubStationAlpha();
            var ssa = new SubStationAlpha();
            var subtitle = Load(assa);
            subtitle.Paragraphs[1].Text = comment;

            assa.RemoveNativeFormatting(subtitle, ssa);
            var reloaded = new Subtitle();
            ssa.LoadSubtitle(reloaded, ssa.ToText(subtitle, "test").SplitToLines(), null);

            Assert.Equal(new[] { "One", comment, "Two" }, reloaded.Paragraphs.Select(p => p.Text));
            Assert.True(reloaded.Paragraphs[1].IsComment);
        }
    }
}
