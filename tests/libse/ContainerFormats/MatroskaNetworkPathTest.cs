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

    [Fact]
    public void TempFileIsLocal()
    {
        Assert.False(IsNetworkPath(Path.Combine(Path.GetTempPath(), "movie.mkv")));
    }

    [Fact]
    public void UncPathIsNetwork()
    {
        Assert.True(IsNetworkPath(@"\\server\share\movie.mkv"));
    }
}
