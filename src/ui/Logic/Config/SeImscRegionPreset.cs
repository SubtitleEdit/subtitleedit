using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Logic.Config;

public record SeImscRegion(string Id, decimal X, decimal Y, decimal Width, decimal Height, string DisplayAlign, string TextAlign)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool FitsFrame => X >= 0 && Y >= 0 && Width > 0 && Height > 0 && X <= 100 && Y <= 100 &&
                             Width <= 100 - X && Height <= 100 - Y;
}

public record SeImscRegionPreset(string Name, string DefaultRegion, List<SeImscRegion> Regions)
{
    public override string ToString() => Name;
}
