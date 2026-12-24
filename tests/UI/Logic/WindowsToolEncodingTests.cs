using Nikse.SubtitleEdit.Features.Ocr.Engines;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.SevenZipExtractor;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace UITests.Logic;

public partial class WindowsToolEncodingTests
{
    [Theory]
    [InlineData(936)]
    [InlineData(1252)]
    [Trait("Category", "ExternalToolEncoding")]
    public async Task RedirectedUtf8_SurvivesLegacyConsole(int codePage)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Requires Windows console code pages.");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        // A test host launched with redirected handles may have no console. Set the
        // code page in this process, since a workflow shell's chcp need not reach it.
        var original = GetConsoleOutputCP();
        if (original == 0)
        {
            Assert.True(AllocConsole() != 0);
        }

        try
        {
            Assert.True(SetConsoleOutputCP(codePage) != 0);
            Assert.Equal(codePage, GetConsoleOutputCP());
            await CheckPipes(codePage);
        }
        finally
        {
            Assert.True(original == 0 ? FreeConsole() != 0 : SetConsoleOutputCP(original) != 0);
        }
    }

    private static async Task CheckPipes(int codePage)
    {
        const string sample = """{"full_text":"今回の企画って何するか聞いてますか？ — Café"}""";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(folder.FullName, "sample.txt"), Encoding.UTF8.GetBytes(sample));

            // Negative control: prove that removing the encoding would break this run.
            using var control = Start(new ProcessStartInfo { RedirectStandardOutput = true, RedirectStandardError = true });
            Assert.Equal(codePage, control.StandardOutput.CurrentEncoding.CodePage);
            Assert.NotEqual(sample, await control.StandardOutput.ReadToEndAsync());
            await control.WaitForExitAsync();
            Assert.Equal(0, control.ExitCode);

            await Check(CrispEmbedOcr.CreateCliStartInfo("crispembed", "--json"));
            await Check(MicrophoneRecorder.CreateDeviceProbeStartInfo("ffmpeg", "-list_devices true"));
            await Check(YtDlpDownloadService.CreateTitleStartInfo("yt-dlp"));
            await Check(YtDlpDownloadService.CreateDownloadStartInfo("yt-dlp"));
            await Check(Unpacker.CreateExtractionStartInfo("7za", "archive.7z", "output"));
            await Check(CrispAsrProcess.CreateStartInfo("crispasr"));

            // FFmpeg can carry binary media on stdout. Only its diagnostics are text.
            using var ffmpeg = FfmpegGenerator.GetProcess("-version", null);
            using var decoder = FfmpegGenerator.DecodeToRawPcm("in.wav", "out.raw", 16000, 1, (_, _) => { });
            await Check(ffmpeg.StartInfo, checkOutput: false);
            await Check(decoder.StartInfo, checkOutput: false);
        }
        finally
        {
            folder.Delete(true);
        }

        async Task Check(ProcessStartInfo info, bool checkOutput = true)
        {
            using var process = Start(info);
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.Equal(0, process.ExitCode);
            Assert.Equal(sample, await error);
            var text = await output;
            if (checkOutput)
            {
                Assert.Equal(sample, text);
            }
        }

        // Replace only the command. TYPE copies the same BOM-less bytes to both
        // redirected pipes, without having to install any OCR models or media tools.
        Process Start(ProcessStartInfo info)
        {
            info.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            info.WorkingDirectory = folder.FullName;
            info.ArgumentList.Clear();
            info.Arguments = "/d /c type sample.txt & type sample.txt 1>&2";
            return Process.Start(info)!;
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial int GetConsoleOutputCP();

    [LibraryImport("kernel32.dll")]
    private static partial int SetConsoleOutputCP(int codePage);

    [LibraryImport("kernel32.dll")]
    private static partial int AllocConsole();

    [LibraryImport("kernel32.dll")]
    private static partial int FreeConsole();
}
