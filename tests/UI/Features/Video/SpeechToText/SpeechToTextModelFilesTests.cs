using Nikse.SubtitleEdit.Features.Video.SpeechToText;

namespace UITests.Features.Video.SpeechToText;

public class SpeechToTextModelFilesTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "se-models-root");

    private static string P(params string[] parts) => Path.GetFullPath(Path.Combine([Root, .. parts]));

    [Fact]
    public void SelectFiles_KeepsOwnExistingFiles()
    {
        var own = new[] { P("a.bin") };
        var result = SpeechToTextModelFiles.SelectFiles(Root, own, [], f => f == P("a.bin"));
        Assert.Equal([P("a.bin")], result);
    }

    [Fact]
    public void SelectFiles_SkipsFilesSharedWithOtherModels()
    {
        var own = new[] { P("model-q8.gguf"), P("tokenizer.json") };
        var others = new[] { P("model-f16.gguf"), P("tokenizer.json") };
        var result = SpeechToTextModelFiles.SelectFiles(Root, own, others, _ => true);
        Assert.Contains(P("model-q8.gguf"), result);
        Assert.DoesNotContain(P("tokenizer.json"), result);
    }

    [Fact]
    public void SelectFiles_IncludesPartialDownload()
    {
        var own = new[] { P("a.bin") };
        var result = SpeechToTextModelFiles.SelectFiles(Root, own, [], f => f == P("a.bin") + ".$$$");
        Assert.Equal([P("a.bin") + ".$$$"], result);
    }

    [Fact]
    public void SelectFiles_NeverReturnsPathsOutsideModelsFolder()
    {
        var outside = Path.GetFullPath(Path.Combine(Root, "..", "crispasr"));
        var result = SpeechToTextModelFiles.SelectFiles(Root, [outside, Root], [], _ => true);
        Assert.Empty(result);
    }

    [Fact]
    public void SelectFiles_SkipsMissingFiles()
    {
        var result = SpeechToTextModelFiles.SelectFiles(Root, [P("missing.bin")], [], _ => false);
        Assert.Empty(result);
    }

    [Theory]
    [InlineData("sub", true)]
    [InlineData("sub/deeper", true)]
    [InlineData("", false)]
    [InlineData("..", false)]
    public void IsStrictlyInside_Cases(string relative, bool expected)
    {
        var path = relative.Length == 0 ? Root : Path.Combine(Root, relative);
        Assert.Equal(expected, SpeechToTextModelFiles.IsStrictlyInside(Root, path));
    }

    [Fact]
    public void IsStrictlyInside_SiblingWithSamePrefix_IsFalse()
    {
        Assert.False(SpeechToTextModelFiles.IsStrictlyInside(Root, Root + "-other/a.bin"));
    }

    [Fact]
    public void GetSizeAndDelete_WorkOnFilesAndFolders()
    {
        var dir = Path.Combine(Path.GetTempPath(), "se-models-del-" + Guid.NewGuid().ToString("N"));
        var folderModel = Path.Combine(dir, "faster-whisper-x");
        Directory.CreateDirectory(folderModel);
        File.WriteAllBytes(Path.Combine(folderModel, "model.bin"), new byte[100]);
        var fileModel = Path.Combine(dir, "ggml-x.bin");
        File.WriteAllBytes(fileModel, new byte[50]);
        try
        {
            Assert.Equal(150, SpeechToTextModelFiles.GetSize([folderModel, fileModel]));
            SpeechToTextModelFiles.Delete([folderModel, fileModel]);
            Assert.False(Directory.Exists(folderModel));
            Assert.False(File.Exists(fileModel));
            Assert.True(Directory.Exists(dir));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
