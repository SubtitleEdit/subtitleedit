using System.Text;
using Nikse.SubtitleEdit.Core.Common;
using SeConv.Core;
using Xunit;

namespace SeConvTests.Core;

public class AtomicFileWriterTest : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "seconv-atomic-" + Guid.NewGuid().ToString("N"));

    public AtomicFileWriterTest()
    {
        Directory.CreateDirectory(_folder);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MaximumLengthTarget_RemainsIntactOnFailure(bool viaPath)
    {
        var path = Path.Combine(_folder, new string('a', 251) + ".sub");
        File.WriteAllText(path, "old");
        if (viaPath)
        {
            Assert.Throws<InvalidOperationException>(() => AtomicFileWriter.WriteViaTempPath(path, temp =>
            {
                File.WriteAllText(temp, "partial");
                throw new InvalidOperationException();
            }, ".idx"));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => AtomicFileWriter.Write(path, stream =>
            {
                stream.Write("partial"u8);
                throw new InvalidOperationException();
            }));
        }

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public void Write_InterruptedMidWrite_KeepsOldContentAndLeavesNoTempFile()
    {
        // Issue #15829: --overwrite emptied the input when the process died mid-write.
        var path = Path.Combine(_folder, "subs.srt");
        File.WriteAllText(path, "old content");

        Assert.Throws<InvalidOperationException>(() => AtomicFileWriter.Write(path, s =>
        {
            s.Write("new"u8);
            throw new InvalidOperationException("killed");
        }));

        Assert.Equal("old content", File.ReadAllText(path));
        Assert.Equal(new[] { path }, Directory.GetFiles(_folder));
    }

    [Fact]
    public void WriteViaTempPath_MovesFileAndCompanionIntoPlace()
    {
        var path = Path.Combine(_folder, "movie.sub");
        File.WriteAllText(path, "old sub");
        File.WriteAllText(Path.ChangeExtension(path, ".idx"), "old idx");

        AtomicFileWriter.WriteViaTempPath(path, temp =>
        {
            Assert.NotEqual(path, temp);
            Assert.Equal(".sub", Path.GetExtension(temp));
            File.WriteAllText(temp, "new sub");
            File.WriteAllText(Path.ChangeExtension(temp, ".idx"), "new idx");
        }, ".idx");

        Assert.Equal("new sub", File.ReadAllText(path));
        Assert.Equal("new idx", File.ReadAllText(Path.ChangeExtension(path, ".idx")));
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    [Fact]
    public void WriteViaTempPath_Throws_KeepsOldFilesAndDeletesTempFiles()
    {
        var path = Path.Combine(_folder, "movie.sub");
        File.WriteAllText(path, "old sub");

        Assert.Throws<OperationCanceledException>(() => AtomicFileWriter.WriteViaTempPath(path, temp =>
        {
            File.WriteAllText(temp, "half");
            File.WriteAllText(Path.ChangeExtension(temp, ".idx"), "half");
            throw new OperationCanceledException();
        }, ".idx"));

        Assert.Equal("old sub", File.ReadAllText(path));
        Assert.Equal(new[] { path }, Directory.GetFiles(_folder));
    }

    [Fact]
    public void WriteAllText_ReplacesContentAndWritesPreamble()
    {
        var path = Path.Combine(_folder, "subs.srt");
        File.WriteAllText(path, "a much longer old content than the new one");

        AtomicFileWriter.WriteAllText(path, "new", new UTF8Encoding(true));

        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'n', (byte)'e', (byte)'w' }, File.ReadAllBytes(path));
        Assert.Equal(new[] { path }, Directory.GetFiles(_folder));
    }

    [Fact]
    public void WriteAllText_NoPreambleEncoding_MatchesFileWriteAllText()
    {
        var path = Path.Combine(_folder, "subs.srt");
        AtomicFileWriter.WriteAllText(path, "new", new UTF8Encoding(false));
        Assert.Equal("new"u8.ToArray(), File.ReadAllBytes(path));
    }

    [Fact]
    public void SaveSubtitle_OverwritesInputInPlace()
    {
        var path = Path.Combine(_folder, "subs.srt");
        File.WriteAllText(path, "1\r\n00:00:05,000 --> 00:00:07,000\r\nHello\r\n\r\n");
        var subtitle = LibSEIntegration.LoadSubtitle(path);
        subtitle.Paragraphs[0].StartTime.TotalMilliseconds -= 2000;
        subtitle.Paragraphs[0].EndTime.TotalMilliseconds -= 2000;

        LibSEIntegration.SaveSubtitle(subtitle, path, "SubRip");

        Assert.Contains("00:00:03,000 --> 00:00:05,000", File.ReadAllText(path));
        Assert.Equal(new[] { path }, Directory.GetFiles(_folder));
    }

    [Fact]
    public void SaveSubtitle_BinaryFormat_WritesViaTempFile()
    {
        var path = Path.Combine(_folder, "subs.stl");
        File.WriteAllText(path, "old");
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Hello", 1000, 2000));

        LibSEIntegration.SaveSubtitle(subtitle, path, "EBU STL");

        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length > 1024);
        Assert.Equal(new[] { path }, Directory.GetFiles(_folder));
    }

    [Fact]
    public void Write_TempFileHasNoLeadingDot()
    {
        // Issue #17404: on some macOS volumes a new dot-file gets a hidden flag that the rename keeps.
        var path = Path.Combine(_folder, "subs.srt");
        string[] during = [];

        AtomicFileWriter.Write(path, s =>
        {
            during = Directory.GetFiles(_folder);
            s.Write("new"u8);
        });

        var temp = Assert.Single(during);
        Assert.False(Path.GetFileName(temp).StartsWith('.'));
        Assert.NotEqual(".srt", Path.GetExtension(temp));
    }

    [Fact]
    public void WriteViaTempPath_TempFileHasNoLeadingDot()
    {
        var path = Path.Combine(_folder, "movie.sub");

        AtomicFileWriter.WriteViaTempPath(path, temp =>
        {
            Assert.False(Path.GetFileName(temp).StartsWith('.'));
            File.WriteAllText(temp, "new sub");
        });

        Assert.Equal("new sub", File.ReadAllText(path));
    }

    [Fact]
    public void HardStopMidWrite_DeletesVisibleTempFiles_KeepsOldOutput()
    {
        // The temp names have no leading dot (#17404), so a second Ctrl+C or SIGTERM mid-write
        // must not leave "movie.tmp_xxx.sub" / ".idx" next to the output.
        var path = Path.Combine(_folder, "movie.sub");
        var idx = Path.ChangeExtension(path, ".idx");
        File.WriteAllText(path, "old sub");
        File.WriteAllText(idx, "old idx");

        Assert.ThrowsAny<IOException>(() => AtomicFileWriter.WriteViaTempPath(path, temp =>
        {
            File.WriteAllText(temp, "half");
            File.WriteAllText(Path.ChangeExtension(temp, ".idx"), "half");
            Assert.Contains(temp, AtomicFileWriter.GetActiveTempFiles());

            AtomicFileWriter.DeleteActiveTempFiles(_folder); // what the exit handlers do

            Assert.False(File.Exists(temp));
            Assert.False(File.Exists(Path.ChangeExtension(temp, ".idx")));
        }, ".idx"));

        Assert.Equal("old sub", File.ReadAllText(path));
        Assert.Equal("old idx", File.ReadAllText(idx));
        Assert.Equal(new[] { idx, path }, Directory.GetFiles(_folder).Order());
        Assert.DoesNotContain(AtomicFileWriter.GetActiveTempFiles(), p => p.StartsWith(_folder, StringComparison.Ordinal));
    }

    [Fact]
    public void Write_Finished_NoActiveTempFileLeft()
    {
        var path = Path.Combine(_folder, "subs.srt");
        AtomicFileWriter.WriteAllText(path, "new", new UTF8Encoding(false));

        Assert.Equal("new", File.ReadAllText(path));
        Assert.DoesNotContain(AtomicFileWriter.GetActiveTempFiles(), p => p.StartsWith(_folder, StringComparison.Ordinal));
    }

    [Fact]
    public void Write_TempFileFlaggedHidden_OutputIsNotHidden()
    {
        // Simulates a volume that flags new files hidden (issue #17404) - macOS has the flag.
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var path = Path.Combine(_folder, "subs.srt");
        File.WriteAllText(path, "old");

        AtomicFileWriter.Write(path, s =>
        {
            var temp = Directory.GetFiles(_folder).Single(f => f != path);
            File.SetAttributes(temp, File.GetAttributes(temp) | FileAttributes.Hidden);
            s.Write("new"u8);
        });

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal((FileAttributes)0, File.GetAttributes(path) & FileAttributes.Hidden);
    }

    [Fact]
    public void Write_HiddenTarget_StaysHidden()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var path = Path.Combine(_folder, "subs.srt");
        File.WriteAllText(path, "old");
        File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden);

        AtomicFileWriter.WriteAllText(path, "new", new UTF8Encoding(false));

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal(FileAttributes.Hidden, File.GetAttributes(path) & FileAttributes.Hidden);
    }

    [Fact]
    public void Write_ThroughSymbolicLink_KeepsLink()
    {
        var real = Path.Combine(_folder, "real.srt");
        var link = Path.Combine(_folder, "link.srt");
        File.WriteAllText(real, "old");
        try
        {
            File.CreateSymbolicLink(link, real);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return; // Windows without developer mode cannot create symbolic links.
        }

        AtomicFileWriter.WriteAllText(link, "new", new UTF8Encoding(false));

        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Equal("new", File.ReadAllText(real));
    }
}
