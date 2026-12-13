using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Video.TextToSpeech;

public class TtsLanguage
{
    public string Name { get; set; }
    public string Code { get; set; }

    public TtsLanguage(string name, string code)
    {
        Name = name;
        Code = code;
    }

    public override string ToString()
    {
        // Settings store the original name, even when the automatic choice is translated.
        return Name == "Auto" ? Se.Language.General.Auto : Name;
    }
}
