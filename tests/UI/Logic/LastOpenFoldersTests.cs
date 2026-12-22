using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Logic;

public sealed class LastOpenFoldersTests : IDisposable
{
    private readonly SettingsScope _scope = new("File.LastOpenFolders");
    private readonly string _root = Directory.CreateTempSubdirectory("LastOpenFoldersTests").FullName;

    public LastOpenFoldersTests()
    {
        Se.Settings.File.LastOpenFolders = new Dictionary<string, string>();
    }

    public void Dispose()
    {
        _scope.Dispose();
        Directory.Delete(_root, true);
    }

    [Fact]
    public void EachKindKeepsItsOwnFolder()
    {
        var fonts = MakeFolder("fonts");
        var rules = MakeFolder("rules");
        var fontKind = LastOpenFolders.GetKind(["*.ttf", "*.otf"]);
        var ruleKind = LastOpenFolders.GetKind(["*.template"]);

        LastOpenFolders.Remember(fontKind, Path.Combine(fonts, "a.ttf"));
        LastOpenFolders.Remember(ruleKind, Path.Combine(rules, "a.template"));

        Assert.Equal(fonts, LastOpenFolders.GetStartFolder(fontKind, null));
        Assert.Equal(rules, LastOpenFolders.GetStartFolder(ruleKind, null));
        Assert.Null(LastOpenFolders.GetStartFolder(LastOpenFolders.Videos, null));
    }

    [Fact]
    public void TheCallersFolderWinsWhileItExists()
    {
        var remembered = MakeFolder("remembered");
        var current = MakeFolder("current");
        LastOpenFolders.Remember(LastOpenFolders.Videos, Path.Combine(remembered, "a.mkv"));

        Assert.Equal(current, LastOpenFolders.GetStartFolder(LastOpenFolders.Videos, current));
        Assert.Equal(remembered, LastOpenFolders.GetStartFolder(LastOpenFolders.Videos, Path.Combine(_root, "gone")));
    }

    [Fact]
    public void ADeletedFolderIsNotSuggested()
    {
        var folder = MakeFolder("deleted");
        LastOpenFolders.Remember(LastOpenFolders.Subtitles, Path.Combine(folder, "a.srt"));
        Directory.Delete(folder);

        Assert.Null(LastOpenFolders.GetStartFolder(LastOpenFolders.Subtitles, null));
    }

    [Fact]
    public void TheOrderAndCaseOfTheFilterDoNotMatter()
    {
        Assert.Equal(LastOpenFolders.GetKind(["*.wav", "*.mp3"]), LastOpenFolders.GetKind(["*.MP3", "*.wav"]));
    }

    private string MakeFolder(string name)
    {
        return Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
    }
}
