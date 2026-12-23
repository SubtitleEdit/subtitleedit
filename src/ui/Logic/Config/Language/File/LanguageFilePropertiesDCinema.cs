namespace Nikse.SubtitleEdit.Logic.Config.Language;

public class LanguageFilePropertiesDCinema
{
    public string Title { get; internal set; }
    public string GenerateIdAuto { get; internal set; }
    public string SubtitleId { get; internal set; }
    public string GenerateId { get; internal set; }
    public string Annotation { get; internal set; }
    public string IncludeFontReference { get; internal set; }
    public string EmbedFont { get; internal set; }
    public string InvalidFontReference { get; internal set; }
    public string InvalidStartTime { get; internal set; }
    public string MovieTitle { get; internal set; }
    public string ReelNumber { get; internal set; }
    public string IssueDate { get; internal set; }
    public string Now { get; internal set; }
    public string EditRate { get; internal set; }
    public string TimeCodeRate { get; internal set; }
    public string StartTime { get; internal set; }
    public string FontId { get; internal set; }
    public string FontUri { get; internal set; }
    public string FontEffect { get; internal set; }
    public string EffectColor { get; internal set; }
    public string FadeUpTime { get; internal set; }
    public string FadeDownTime { get; internal set; }
    public string ZPosition { get; internal set; }
    public string ZPositionHelp { get; internal set; }
    public string FontFile { get; internal set; }
    public string ChooseFontFile { get; internal set; }
    public string FontFileMissing { get; internal set; }
    public string ReelDuration { get; internal set; }
    public string ReelDurationHint { get; internal set; }
    public string ReelDurationInvalid { get; internal set; }
    public string EditRateInvalid { get; internal set; }

    public LanguageFilePropertiesDCinema()
    {
        Title = "D-Cinema SMPTE properties";
        GenerateIdAuto = "Generate new ID on save";
        SubtitleId = "Subtitle ID";
        GenerateId = "Generate ID";
        Annotation = "Annotation";
        IncludeFontReference = "Include LoadFont reference in XML";
        EmbedFont = "Include LoadFont and embed the font in MXF";
        InvalidFontReference = "Enter a font ID and a valid urn:uuid: font URI, or generate a new URI.";
        InvalidStartTime = "Enter a start time in HH:MM:SS:FF at the selected frame rate.";
        MovieTitle = "Movie title";
        ReelNumber = "Reel number";
        IssueDate = "Issue date";
        Now = "Now";
        EditRate = "Edit rate";
        TimeCodeRate = "Time code rate";
        StartTime = "Start time";
        FontId = "Font ID";
        FontUri = "Font URI";
        FontEffect = "Font effect";
        EffectColor = "Effect color";
        FadeUpTime = "Fade up time";
        FadeDownTime = "Fade down time";
        ZPosition = "Z-position";
        ZPositionHelp = "Positive numbers move text away, negative numbers move text closer, if z-position is zero then it's 2D";
        FontFile = "Font file";
        ChooseFontFile = "Choose font file";
        FontFileMissing = "Choose the TrueType/OpenType font file to embed in the MXF track file.";
        ReelDuration = "Reel duration";
        ReelDurationHint = "HH:MM:SS:FF - the picture length, which every asset of a DCP reel must have. Empty = until the last subtitle.";
        ReelDurationInvalid = "Reel duration must be empty or HH:MM:SS:FF.";
        EditRateInvalid = "Edit rate \"{0}\" is not a D-Cinema composition edit rate. Use one of: {1}.";
    }

}