using Avalonia.Media;

namespace Nikse.SubtitleEdit.Logic;

internal static class SpeakerPalette
{
    internal static readonly (Color Dark, Color Light, Color DarkText, Color LightText)[] Colors =
    [
        (Color.Parse("#3C3489"), Color.Parse("#EEEDFE"), Color.Parse("#CECBF6"), Color.Parse("#3C3489")),
        (Color.Parse("#085041"), Color.Parse("#E1F5EE"), Color.Parse("#9FE1CB"), Color.Parse("#085041")),
        (Color.Parse("#712B13"), Color.Parse("#FAECE7"), Color.Parse("#F5C4B3"), Color.Parse("#712B13")),
        (Color.Parse("#72243E"), Color.Parse("#FBEAF0"), Color.Parse("#F4C0D1"), Color.Parse("#72243E")),
        (Color.Parse("#0C447C"), Color.Parse("#E6F1FB"), Color.Parse("#B5D4F4"), Color.Parse("#0C447C")),
        (Color.Parse("#633806"), Color.Parse("#FAEEDA"), Color.Parse("#FAC775"), Color.Parse("#633806")),
    ];

    /// <summary>The same speaker gets the same color in every run (string.GetHashCode is randomized per process).</summary>
    internal static int GetIndex(string actor)
    {
        var hash = 0;
        foreach (var c in actor.ToUpperInvariant())
        {
            hash = unchecked(hash * 31 + c);
        }

        return (int)((uint)hash % (uint)Colors.Length);
    }
}
