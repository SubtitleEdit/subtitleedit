namespace Nikse.SubtitleEdit.UiLogic.Media;

public static class MediaOutputPath
{
    public static string Available(string folder, string stem, string suffix, string extension)
    {
        for (var i = 1; ; i++)
        {
            var ending = i == 1 ? suffix + extension : $"{suffix}_{i}{extension}";
            var path = FileNameLengthHelper.Combine(folder, stem, ending);
            if (!Path.Exists(path))
            {
                return path;
            }
        }
    }

    // Keep staging on the target volume and retain the extension used by ffmpeg.
    public static string Staging(string output, string extension) =>
        Path.Combine(Path.GetDirectoryName(output) ?? string.Empty, $".se-{Guid.NewGuid():N}{extension}");
}
