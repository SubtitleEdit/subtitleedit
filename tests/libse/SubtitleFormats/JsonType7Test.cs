using System.Text.Json;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class JsonType7Test
{
    [Fact]
    public void ExportWritesThreeArraysInOneJsonObject()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("First", 1250, 2400));
        subtitle.Paragraphs.Add(new Paragraph("Say \"hello\"", 3200, 4700));

        using var document = JsonDocument.Parse(new JsonType7().ToText(subtitle, "test"));
        var root = document.RootElement;
        Assert.Equal(new[] { 1250, 3200 }, root.GetProperty("start").EnumerateArray().Select(x => x.GetInt32()));
        Assert.Equal(new[] { 2400, 4700 }, root.GetProperty("end").EnumerateArray().Select(x => x.GetInt32()));
        Assert.Equal(new[] { "First", "Say \"hello\"" }, root.GetProperty("text").EnumerateArray().Select(x => x.GetString()));
    }
}
