using System.Globalization;

namespace Nikse.SubtitleEdit.UiLogic.Export;

internal static class DCinemaImagePosition
{
    // D-Cinema measures each offset as a percentage from the aligned edge of the frame.
    public static (string HorizontalAlignment, string VerticalAlignment, string HPos, string VPos) Get(ImageParameter param)
    {
        if (param.CropTransparentPixels && param.OverridePosition is { } position)
        {
            return ("left", "top", Percent(position.X, param.ScreenWidth), Percent(position.Y, param.ScreenHeight));
        }

        var horizontal = param.Alignment switch
        {
            ExportAlignment.TopLeft or ExportAlignment.MiddleLeft or ExportAlignment.BottomLeft => "left",
            ExportAlignment.TopRight or ExportAlignment.MiddleRight or ExportAlignment.BottomRight => "right",
            _ => "center",
        };
        var vertical = param.Alignment switch
        {
            ExportAlignment.TopLeft or ExportAlignment.TopCenter or ExportAlignment.TopRight => "top",
            ExportAlignment.MiddleLeft or ExportAlignment.MiddleCenter or ExportAlignment.MiddleRight => "center",
            _ => "bottom",
        };

        var x = horizontal == "center" ? "0" : Percent(param.LeftRightMargin, param.ScreenWidth);
        var y = vertical == "center" ? "0" : Percent(param.BottomTopMargin, param.ScreenHeight);
        return (horizontal, vertical, x, y);
    }

    private static string Percent(int margin, int dimension) =>
        dimension > 0 ? (100.0 * margin / dimension).ToString("0.###", CultureInfo.InvariantCulture) : "0";
}
