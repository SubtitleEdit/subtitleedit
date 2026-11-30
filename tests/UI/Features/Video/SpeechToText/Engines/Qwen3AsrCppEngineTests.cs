using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

namespace UITests.Features.Video.SpeechToText.Engines;

public class Qwen3AsrCppEngineTests
{
    [Fact]
    public void Models_Includes_ExpectedQwen3Variants()
    {
        var engine = new Qwen3AsrCppEngine();
        var modelNames = engine.Models.Select(x => x.Name).ToList();

        Assert.Contains("qwen3-asr-0.6b-f16.gguf", modelNames);
        Assert.Contains("qwen3-asr-0.6b-q8_0.gguf", modelNames);
        Assert.Contains("qwen3-asr-1.7b-f16.gguf", modelNames);
        Assert.Contains("qwen3-asr-1.7b-q8_0.gguf", modelNames);
    }
}

public class Qwen3AsrCppEngineFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "se-qwen3-folder-" + Guid.NewGuid().ToString("N"));
    private string Legacy => Path.Combine(_root, "Qwen3ASR");
    private string Target => Path.Combine(_root, "SpeechToText", "Qwen3ASR");

    public Qwen3AsrCppEngineFolderTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    [Fact]
    public void ResolveFolder_NoLegacy_ReturnsTarget()
    {
        Assert.Equal(Target, Qwen3AsrCppEngine.ResolveFolder(Legacy, Target));
        Assert.False(Directory.Exists(Legacy));
    }

    [Fact]
    public void ResolveFolder_LegacyOnly_MovesIt()
    {
        Directory.CreateDirectory(Path.Combine(Legacy, "models"));
        File.WriteAllText(Path.Combine(Legacy, "models", "m.gguf"), "x");

        var result = Qwen3AsrCppEngine.ResolveFolder(Legacy, Target);

        Assert.Equal(Target, result);
        Assert.False(Directory.Exists(Legacy));
        Assert.True(File.Exists(Path.Combine(Target, "models", "m.gguf")));
    }

    [Fact]
    public void ResolveFolder_EmptyTargetExists_MovesLegacyIntoIt()
    {
        Directory.CreateDirectory(Legacy);
        File.WriteAllText(Path.Combine(Legacy, "a.txt"), "x");
        Directory.CreateDirectory(Target);

        Assert.Equal(Target, Qwen3AsrCppEngine.ResolveFolder(Legacy, Target));
        Assert.True(File.Exists(Path.Combine(Target, "a.txt")));
        Assert.False(Directory.Exists(Legacy));
    }

    [Fact]
    public void ResolveFolder_BothHaveContent_KeepsTargetAndLeavesLegacy()
    {
        Directory.CreateDirectory(Legacy);
        File.WriteAllText(Path.Combine(Legacy, "old.txt"), "x");
        Directory.CreateDirectory(Target);
        File.WriteAllText(Path.Combine(Target, "new.txt"), "x");

        Assert.Equal(Target, Qwen3AsrCppEngine.ResolveFolder(Legacy, Target));
        Assert.True(File.Exists(Path.Combine(Legacy, "old.txt")));
    }
}

public class Qwen3AsrCppEngineFolderSkeletonTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "se-qwen3-skeleton-" + Guid.NewGuid().ToString("N"));
    private string Legacy => Path.Combine(_root, "Qwen3ASR");
    private string Target => Path.Combine(_root, "SpeechToText", "Qwen3ASR");

    public Qwen3AsrCppEngineFolderSkeletonTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    [Fact]
    public void ResolveFolder_TargetHasOnlyEmptyModelsFolder_MovesLegacyInstall()
    {
        Directory.CreateDirectory(Legacy);
        File.WriteAllText(Path.Combine(Legacy, "qwen3-asr-cli"), "x");
        Directory.CreateDirectory(Path.Combine(Target, "models"));

        Assert.Equal(Target, Qwen3AsrCppEngine.ResolveFolder(Legacy, Target));
        Assert.True(File.Exists(Path.Combine(Target, "qwen3-asr-cli")));
        Assert.False(Directory.Exists(Legacy));
    }

    [Fact]
    public void ResolveFolder_LegacyIsEmptySkeleton_RemovesItAndUsesTarget()
    {
        Directory.CreateDirectory(Path.Combine(Legacy, "models"));
        Directory.CreateDirectory(Path.Combine(Target, "models"));

        Assert.Equal(Target, Qwen3AsrCppEngine.ResolveFolder(Legacy, Target));
        Assert.False(Directory.Exists(Legacy));
        Assert.True(Directory.Exists(Path.Combine(Target, "models")));
    }
}
