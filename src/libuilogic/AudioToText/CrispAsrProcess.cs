using System.Diagnostics;
using System.IO;
using System.Text;

namespace Nikse.SubtitleEdit.UiLogic.AudioToText;

public static class CrispAsrProcess
{
    public static ProcessStartInfo CreateStartInfo(string executable, string arguments = "")
    {
        return new ProcessStartInfo(executable, arguments)
        {
            WindowStyle = ProcessWindowStyle.Hidden,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            StandardErrorEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(executable),
        };
    }
}
