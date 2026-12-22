namespace Nikse.SubtitleEdit.Logic.Config.Language.Tools;

public class LanguageFixMarkup
{
    public string Title { get; set; } = "Fix markup";
    public string BalanceTags { get; set; } = "Balance tags across subtitles";
    public string JoinSplitTags { get; set; } = "Join tags split across lines";
    public string QuoteAttributes { get; set; } = "Quote unquoted font attributes";
    public string RemoveEmptyTags { get; set; } = "Remove empty tags";
    public string RemoveDuplicateTags { get; set; } = "Remove duplicate nested tags";
    public string FixNesting { get; set; } = "Fix crossed closing tags";
}
