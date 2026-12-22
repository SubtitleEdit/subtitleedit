using System.Text;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

public class SubtitleFileWriterTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    private readonly SubtitleFileWriter _writer = new();

    public void Dispose() => _folder.Delete(true);

    [Fact]
    public async Task FailedWrite_PreservesDestinationAndCleansUp()
    {
        var path = Path.Combine(_folder.FullName, "movie.srt");
        File.WriteAllText(path, "original");
        await Assert.ThrowsAsync<IOException>(() => _writer.WriteAsync(path, stream =>
        {
            stream.WriteByte(42);
            throw new IOException("Simulated disk failure");
        }));

        Assert.Equal("original", File.ReadAllText(path));
        Assert.Single(_folder.GetFiles());
    }

    [Fact]
    public async Task CreateAndReplace_KeepEncodingAndBinaryBytes()
    {
        var path = Path.Combine(_folder.FullName, "movie.stl");
        await _writer.WriteTextAsync(path, "ø", Encoding.Unicode);
        Assert.Equal(new byte[] { 255, 254, 248, 0 }, File.ReadAllBytes(path));
        await _writer.WriteAsync(path, stream => stream.WriteByte(42));
        Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(path));
        Assert.Single(_folder.GetFiles());
    }

    [Fact]
    public async Task SaveThroughLink_PreservesLinkAndPrivateMode()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = Path.Combine(_folder.FullName, "movie.srt");
        File.WriteAllText(path, "before");
        var mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        File.SetUnixFileMode(path, mode);
        var link = Path.Combine(_folder.FullName, "link.srt");
        File.CreateSymbolicLink(link, path);
        await _writer.WriteTextAsync(link, "after", Encoding.UTF8);
        Assert.Equal(path, new FileInfo(link).LinkTarget);
        Assert.Equal("after", File.ReadAllText(path));
        Assert.Equal(mode, File.GetUnixFileMode(path));
    }

    [Fact]
    public async Task ReplaceReportsMissingFile_WhenBothExist_RenamesCompletedFile()
    {
        var path = Path.Combine(_folder.FullName, "movie.srt");
        File.WriteAllText(path, "original");
        var writer = new SubtitleFileWriter(replace: (_, _, _) => throw new FileNotFoundException());

        await writer.WriteTextAsync(path, "字幕", Encoding.Unicode);

        Assert.Equal("字幕", File.ReadAllText(path));
        Assert.Single(_folder.GetFiles());
    }

    [Fact]
    public async Task DestinationDisappears_DoesNotRecreateIt()
    {
        var path = Path.Combine(_folder.FullName, "movie.srt");
        File.WriteAllText(path, "original");
        var writer = new SubtitleFileWriter(replace: (_, destination, _) =>
        {
            File.Delete(destination);
            throw new FileNotFoundException();
        });

        await Assert.ThrowsAsync<FileNotFoundException>(() => writer.WriteTextAsync(path, "edit", Encoding.UTF8));
        Assert.Empty(_folder.GetFiles());
    }

    [Fact]
    public async Task ReplaceAndRenameUnsupported_PreservesOriginal()
    {
        var path = Path.Combine(_folder.FullName, "movie.srt");
        File.WriteAllText(path, "original");
        var writer = new SubtitleFileWriter(
            replace: (_, _, _) => throw new FileNotFoundException(),
            move: (_, _, _) => throw new NotSupportedException());

        await Assert.ThrowsAsync<NotSupportedException>(() => writer.WriteTextAsync(path, "edit", Encoding.UTF8));
        Assert.Equal("original", File.ReadAllText(path));
        Assert.Single(_folder.GetFiles());
    }

    [Theory]
    [InlineData(unchecked((int)0x80070020))]
    [InlineData(unchecked((int)0x80070021))]
    public async Task TransientLock_RetriesReplaceUsingSameCompletedFile(int hResult)
    {
        var path = Path.Combine(_folder.FullName, "movie.srt");
        File.WriteAllText(path, "original");
        var attempts = 0;
        var writes = 0;
        var writer = new SubtitleFileWriter(replace: (source, destination, backup) =>
        {
            Assert.Equal("original", File.ReadAllText(destination));
            if (++attempts < 3)
            {
                throw new IOException("Locked", hResult);
            }

            File.Replace(source, destination, backup);
        });

        await writer.WriteAsync(path, stream =>
        {
            writes++;
            stream.WriteByte(42);
        });

        Assert.Equal(3, attempts);
        Assert.Equal(1, writes);
        Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(path));
        Assert.Single(_folder.GetFiles());
    }

    [Fact]
    public async Task LockingWriterChangesDestination_DoesNotOverwriteExternalEdit()
    {
        var path = Path.Combine(_folder.FullName, "movie.srt");
        File.WriteAllText(path, "original");
        var attempts = 0;
        var writer = new SubtitleFileWriter(replace: (source, destination, backup) =>
        {
            if (++attempts == 1)
            {
                File.WriteAllText(destination, "external edit");
                throw new IOException("Locked", unchecked((int)0x80070020));
            }

            File.Replace(source, destination, backup);
        });

        await Assert.ThrowsAsync<IOException>(() => writer.WriteTextAsync(path, "edit", Encoding.UTF8));
        Assert.Equal(1, attempts);
        Assert.Equal("external edit", File.ReadAllText(path));
        Assert.Single(_folder.GetFiles());
    }

    [Fact]
    public async Task PersistentLock_StopsRetryingAndPreservesOriginal()
    {
        var path = Path.Combine(_folder.FullName, "movie.srt");
        File.WriteAllText(path, "original");
        var attempts = 0;
        var error = new IOException("Locked", unchecked((int)0x80070020));
        var writer = new SubtitleFileWriter(replace: (_, _, _) =>
        {
            attempts++;
            throw error;
        });

        Assert.Same(error, await Assert.ThrowsAsync<IOException>(() => writer.WriteTextAsync(path, "edit", Encoding.UTF8)));
        Assert.Equal(4, attempts);
        Assert.Equal("original", File.ReadAllText(path));
        Assert.Single(_folder.GetFiles());
    }

    private static IOException CannotRemoveOriginal() =>
        new("Unable to remove the file to be replaced", unchecked((int)0x80070497));

    [Fact]
    public async Task CannotRemoveOriginal_BacksUpBeforeWritingCompletedBytes()
    {
        var path = Path.Combine(_folder.FullName, "movie.ass");
        File.WriteAllText(path, "original subtitle", Encoding.Unicode);
        var original = File.ReadAllBytes(path);
        var writer = new SubtitleFileWriter(replace: (_, _, _) => throw CannotRemoveOriginal());

        await writer.WriteAsync(path, stream => stream.WriteByte(42));

        Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(path));
        var backup = Assert.Single(_folder.GetFiles("movie.ass.*.bak"));
        Assert.Equal(original, File.ReadAllBytes(backup.FullName));
        Assert.Equal(2, _folder.GetFiles().Length);
    }

    [Fact]
    public async Task CannotRemoveOriginal_RepeatedSavesKeepOnlyTheNewestBackup()
    {
        var path = Path.Combine(_folder.FullName, "movie.ass");
        var other = Path.Combine(_folder.FullName, "movie.ass.old.bak");
        File.WriteAllText(path, "original");
        File.WriteAllText(other, "not ours");
        var writer = new SubtitleFileWriter(replace: (_, _, _) => throw CannotRemoveOriginal());

        await writer.WriteTextAsync(path, "first", new UTF8Encoding(false));
        await writer.WriteTextAsync(path, "second", new UTF8Encoding(false));
        await writer.WriteTextAsync(path, "third", new UTF8Encoding(false));

        Assert.Equal("third", File.ReadAllText(path));
        Assert.Equal("not ours", File.ReadAllText(other));
        var backup = Assert.Single(_folder.GetFiles("*.bak"), f => f.FullName != other);
        Assert.Equal("second", File.ReadAllText(backup.FullName));
    }

    [Fact]
    public async Task CannotRemoveOriginal_BackupCollisionLeavesBothFilesIntact()
    {
        var path = Path.Combine(_folder.FullName, "movie.ass");
        File.WriteAllText(path, "original");
        var writer = new SubtitleFileWriter(replace: (source, destination, _) =>
        {
            File.WriteAllText($"{destination}.{Path.GetFileName(source)}.bak", "previous");
            throw CannotRemoveOriginal();
        });

        await Assert.ThrowsAsync<IOException>(() => writer.WriteTextAsync(path, "edit", Encoding.UTF8));

        Assert.Equal("original", File.ReadAllText(path));
        Assert.Equal("previous", File.ReadAllText(Assert.Single(_folder.GetFiles("*.bak")).FullName));
        Assert.Equal(2, _folder.GetFiles().Length);
    }

    [Theory]
    [InlineData("external edit")]
    [InlineData("new text")]
    public async Task CannotRemoveOriginal_DoesNotOverwriteExternalEdit(string edit)
    {
        var path = Path.Combine(_folder.FullName, "movie.ass");
        File.WriteAllText(path, "original");
        var writer = new SubtitleFileWriter(replace: (_, destination, _) =>
        {
            File.WriteAllText(destination, edit);
            File.SetLastWriteTimeUtc(destination, DateTime.UtcNow.AddMinutes(-1));
            throw CannotRemoveOriginal();
        });

        await Assert.ThrowsAsync<IOException>(() => writer.WriteTextAsync(path, "edit", Encoding.UTF8));
        Assert.Equal(edit, File.ReadAllText(path));
        Assert.Single(_folder.GetFiles());
    }

    [Fact]
    public async Task CannotRemoveOriginal_DoesNotRecreateMissingDestination()
    {
        var path = Path.Combine(_folder.FullName, "movie.ass");
        File.WriteAllText(path, "original");
        var writer = new SubtitleFileWriter(replace: (_, destination, _) =>
        {
            File.Delete(destination);
            throw CannotRemoveOriginal();
        });

        await Assert.ThrowsAsync<FileNotFoundException>(() => writer.WriteTextAsync(path, "edit", Encoding.UTF8));
        Assert.Empty(_folder.GetFiles());
    }

    [Fact]
    public async Task ReplaceFailsWithUnrelatedError_PreservesOriginal()
    {
        var path = Path.Combine(_folder.FullName, "movie.srt");
        File.WriteAllText(path, "original");
        var error = new IOException("Disk failure");
        var attempts = 0;
        var writer = new SubtitleFileWriter(replace: (_, _, _) =>
        {
            attempts++;
            throw error;
        });

        Assert.Same(error, await Assert.ThrowsAsync<IOException>(() => writer.WriteTextAsync(path, "edit", Encoding.UTF8)));
        Assert.Equal(1, attempts);
        Assert.Equal("original", File.ReadAllText(path));
        Assert.Single(_folder.GetFiles());
    }

    [Fact]
    public async Task SaveAsLock_DoesNotOverwriteFileCreatedDuringRetry()
    {
        var path = Path.Combine(_folder.FullName, "movie.srt");
        var attempts = 0;
        var writer = new SubtitleFileWriter(move: (source, destination, overwrite) =>
        {
            if (++attempts == 1)
            {
                File.WriteAllText(destination, "other");
                throw new IOException("Locked", unchecked((int)0x80070020));
            }

            File.Move(source, destination, overwrite);
        });

        await Assert.ThrowsAnyAsync<IOException>(() => writer.WriteTextAsync(path, "edit", Encoding.UTF8));
        Assert.Equal(2, attempts);
        Assert.Equal("other", File.ReadAllText(path));
        Assert.Single(_folder.GetFiles());
    }

    [Fact]
    public async Task SaveAsWithoutRename_CopiesCompletedFile()
    {
        var path = Path.Combine(_folder.FullName, "movie.stl");
        var writer = new SubtitleFileWriter(move: (_, _, _) => throw new IOException("Unsupported", unchecked((int)0x80070032)));

        await writer.WriteAsync(path, stream => stream.WriteByte(42));

        Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(path));
        Assert.Single(_folder.GetFiles());
    }

    [Fact]
    public async Task SaveAsWithoutRename_DoesNotOverwriteNewArrival()
    {
        var path = Path.Combine(_folder.FullName, "movie.srt");
        var writer = new SubtitleFileWriter(move: (_, destination, _) =>
        {
            File.WriteAllText(destination, "other");
            throw new FileNotFoundException();
        });

        await Assert.ThrowsAnyAsync<IOException>(() => writer.WriteTextAsync(path, "edit", Encoding.UTF8));
        Assert.Equal("other", File.ReadAllText(path));
        Assert.Single(_folder.GetFiles());
    }
}
