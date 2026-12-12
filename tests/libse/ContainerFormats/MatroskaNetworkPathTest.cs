using System.Reflection;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;

namespace LibSETests.ContainerFormats;

/// <summary>
/// A Samba share mounted on Linux/macOS is just a directory, so the network check that picks
/// the large read buffer only saw UNC paths and mapped drive letters - an MKV on /mnt/nas got
/// the 4 KB local-disk buffer and crawled open at 2-5 MB/s (#17260).
/// </summary>
public class MatroskaNetworkPathTest
{
    private static bool IsNetworkFileSystem(string format) =>
        (bool)typeof(MatroskaFile)
            .GetMethod("IsNetworkFileSystem", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, new object?[] { format })!;

    private static bool IsNetworkPath(string path) =>
        (bool)typeof(MatroskaFile)
            .GetMethod("IsNetworkPath", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, new object?[] { path })!;

    [Theory]
    [InlineData("cifs")]
    [InlineData("smb3")]
    [InlineData("smbfs")]
    [InlineData("nfs4")]
    [InlineData("fuse.kio-fuse")]
    [InlineData("fuse.gvfsd-fuse")]
    [InlineData("fuse.sshfs")]
    public void NetworkFileSystemsAreDetected(string format)
    {
        Assert.True(IsNetworkFileSystem(format));
    }

    [Theory]
    [InlineData("ext4")]
    [InlineData("btrfs")]
    [InlineData("apfs")]
    [InlineData("NTFS")]
    [InlineData("tmpfs")]
    [InlineData("")]
    public void LocalFileSystemsAreNotNetwork(string format)
    {
        Assert.False(IsNetworkFileSystem(format));
    }

    [Theory]
    [InlineData(true, null, null, 64, true)]
    [InlineData(false, null, null, 4, false)]
    [InlineData(true, null, "0", 64, false)]
    [InlineData(false, null, "1", 4, true)]
    [InlineData(true, "256", null, 256, false)]
    [InlineData(true, "256", "1", 256, true)]
    [InlineData(true, "4097", null, 64, true)]
    [InlineData(false, "0", null, 4, false)]
    public void ScanOptionsRespectNetworkAndOverrides(bool network, string? buffer, string? sequential,
        int expectedBufferKiB, bool expectedReadAhead)
    {
        var path = network ? @"\\server\share\movie.mkv" : Path.Combine(Path.GetTempPath(), "movie.mkv");
        var options = ((int, bool))typeof(MatroskaFile)
            .GetMethod("GetReadOptions", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, new object?[] { path, buffer, sequential })!;
        Assert.Equal((expectedBufferKiB * 1024, expectedReadAhead), options);
    }

    [Fact]
    public void TempFileIsLocal()
    {
        var path = Path.Combine(Path.GetTempPath(), "movie.mkv");
        Assert.False(IsNetworkPath(path));
        if (OperatingSystem.IsWindows())
        {
            Assert.False(IsNetworkPath(@"\\?\" + path));
        }
    }

    [Theory]
    [InlineData(@"\\server\share\movie.mkv", true)]
    [InlineData(@"\\?\UNC\server\share\movie.mkv", true)]
    [InlineData(@"\\.\unc\server\share\movie.mkv", true)]
    [InlineData(@"\\?\Volume{01234567-89ab-cdef-0123-456789abcdef}\movie.mkv", false)]
    public void DistinguishesUncFromDevicePaths(string path, bool network)
    {
        Assert.Equal(network, IsNetworkPath(path));
    }
}
