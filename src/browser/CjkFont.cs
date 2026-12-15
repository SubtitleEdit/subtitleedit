using System.Runtime.InteropServices.JavaScript;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using SkiaSharp;

public sealed partial class App
{
    private sealed class CjkFonts : FontCollectionBase
    {
        public override Uri Key { get; } = new("fonts:Cjk");
    }

    [JSExport]
    public static void InstallCjkFont(byte[] bytes)
    {
        var fonts = new CjkFonts();
        using var stream = new MemoryStream(bytes, writable: false);
        if (!fonts.TryAddGlyphTypeface(stream, out var face))
            throw new InvalidDataException("Unable to load the subtitle font.");
        var waveformFace = SKTypeface.FromStream(new MemoryStream(bytes, writable: false))
            ?? throw new InvalidDataException("Unable to load the waveform font.");
        FontManager.Current.AddFontCollection(fonts);
        _table!.FontFamily = new FontFamily($"fonts:Inter#Inter, {fonts.Key}#{face.FamilyName}");
        Timeline.SetFallback(waveformFace);
    }
}
