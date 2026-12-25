using Avalonia.Media;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Logic.Media;

internal readonly record struct ActorPreview(string Label, string Separator, int Size, Color? NameColor, Color? TextColor)
{
    internal static ActorPreview? For(Paragraph line, SeVideo settings)
    {
        var position = settings.PreviewActorName;
        var mode = settings.PreviewActorColors;
        var colorText = mode is ActorColorMode.Text or ActorColorMode.Both;
        if ((position == ActorNamePosition.Off && !colorText) || string.IsNullOrWhiteSpace(line.Actor) ||
            string.IsNullOrWhiteSpace(line.Text) || line.IsComment || Regex.IsMatch(line.Text, @"\{[^{}]*\\p[1-9]"))
        {
            return null;
        }

        var name = line.Actor.Trim().ReplaceLineEndings(" ");
        var label = position switch
        {
            ActorNamePosition.Above => name,
            ActorNamePosition.Before => name + ":",
            _ => string.Empty,
        };
        var separator = position == ActorNamePosition.Above ? Environment.NewLine : " ";
        var color = SpeakerPalette.Colors[SpeakerPalette.GetIndex(name)].DarkText;
        return new ActorPreview(label, separator, Math.Clamp(settings.PreviewActorNameSize, 60, 100),
            mode is ActorColorMode.Name or ActorColorMode.Both ? color : null, colorText ? color : null);
    }

    // Only the player's private ASS copy, before the secondary track is merged.
    internal static void Apply(Subtitle subtitle, SeVideo settings)
    {
        if (settings.PreviewActorName == ActorNamePosition.Off && settings.PreviewActorColors == ActorColorMode.Off)
        {
            return;
        }

        var styles = AdvancedSubStationAlpha.GetStylesFromHeader(subtitle.Header);
        var styleNames = new HashSet<string>(styles, StringComparer.Ordinal);
        var sizes = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var line in subtitle.Paragraphs)
        {
            if (For(line, settings) is not { } actor)
            {
                continue;
            }

            // ASS also writes the actor into a comma-delimited field. Keep separators
            // in the visible label only, otherwise they shift the dialogue columns.
            line.Actor = line.Actor.Replace(',', ';').ReplaceLineEndings(" ");
            var text = ColorTag(actor.TextColor) + line.Text;
            if (actor.Label.Length > 0)
            {
                // Match AdvancedSubStationAlpha.ToText: an empty style selects the
                // first style, while an unknown name falls back to Default.
                var style = string.IsNullOrEmpty(line.Extra) && styles.Count > 0
                    ? styles[0]
                    : styleNames.Contains(line.Extra) ? line.Extra : "Default";
                if (!sizes.TryGetValue(style, out var size))
                {
                    size = AdvancedSubStationAlpha.GetSsaStyle(style, subtitle.Header).FontSize;
                    sizes[style] = size;
                }

                var fontSize = (size * actor.Size / 100).ToString("0.##", CultureInfo.InvariantCulture);
                // Actor metadata is plain text. Keep it from becoming ASS or HTML markup.
                var label = actor.Label.Replace('{', '｛').Replace('}', '｝').Replace('\\', '＼')
                    .Replace('<', '＜').Replace('>', '＞');
                text = @"{\fs" + fontSize + "}" + ColorTag(actor.NameColor) + label + @"{\r}" + actor.Separator + text;
            }

            line.Text = text;
        }
    }

    private static string ColorTag(Color? color) =>
        color is { } c ? $"{{\\1c&H{c.B:X2}{c.G:X2}{c.R:X2}&}}" : string.Empty;
}
