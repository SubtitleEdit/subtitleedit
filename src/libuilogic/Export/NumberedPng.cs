using Nikse.SubtitleEdit.UiLogic.Media;
using System.Globalization;

namespace Nikse.SubtitleEdit.UiLogic.Export;

internal static class NumberedPng
{
    internal static string Suffix(int number) => "_" + number.ToString("0000", CultureInfo.InvariantCulture) + ".png";

    // Return the actual name for the index. Distinct long documents can share a shortened prefix.
    internal static string Write(string folder, string stem, int number, byte[] bytes)
    {
        var suffix = Suffix(number);
        var name = FileNameLengthHelper.Fit(stem, suffix);
        if (name == stem + suffix)
        {
            File.WriteAllBytes(Path.Combine(folder, name), bytes);
            return name;
        }

        for (var i = 2; ; i++)
        {
            var path = Path.Combine(folder, name);
            FileStream stream;
            try
            {
                stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            }
            catch (IOException) when (File.Exists(path))
            {
                name = FileNameLengthHelper.Fit(stem, $"_{i}{suffix}");
                continue;
            }

            using (stream)
            {
                stream.Write(bytes);
            }

            return name;
        }
    }
}
