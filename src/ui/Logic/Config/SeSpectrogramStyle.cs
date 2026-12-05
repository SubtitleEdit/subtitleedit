namespace Nikse.SubtitleEdit.Logic.Config;

public enum SeSpectrogramStyle
{
    Classic,
    ClassicViridis,
    ClassicPlasma,
    ClassicInferno,
    ClassicTurbo,
    Neon,
    Glassline,
    Ember,
}

internal static class SpectrogramStyles
{
    internal static SeSpectrogramStyle Parse(string value) =>
        System.Enum.TryParse<SeSpectrogramStyle>(value, out var style) && System.Enum.IsDefined(style)
            ? style
            : SeSpectrogramStyle.Classic;

    internal static string GetName(SeSpectrogramStyle style) => style switch
    {
        SeSpectrogramStyle.ClassicViridis => Se.Language.Waveform.SpectrogramClassicViridis,
        SeSpectrogramStyle.ClassicPlasma => Se.Language.Waveform.SpectrogramClassicPlasma,
        SeSpectrogramStyle.ClassicInferno => Se.Language.Waveform.SpectrogramClassicInferno,
        SeSpectrogramStyle.ClassicTurbo => Se.Language.Waveform.SpectrogramClassicTurbo,
        SeSpectrogramStyle.Neon => Se.Language.Waveform.SpectrogramNeon,
        SeSpectrogramStyle.Glassline => Se.Language.Waveform.SpectrogramGlassline,
        SeSpectrogramStyle.Ember => Se.Language.Waveform.SpectrogramEmber,
        _ => Se.Language.General.Classic,
    };
}
