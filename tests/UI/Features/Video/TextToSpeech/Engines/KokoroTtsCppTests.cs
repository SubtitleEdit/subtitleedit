using System.IO.Compression;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Voices;

namespace UITests.Features.Video.TextToSpeech.Engines;

public class KokoroTtsCppTests
{
    [Fact]
    public async Task GetVoices_Returns_BakedVoiceList()
    {
        var engine = new KokoroTtsCpp();
        var voices = await engine.GetVoices(string.Empty);

        Assert.Equal(157, voices.Length);
        Assert.Equal(157, (await engine.RefreshVoices("", CancellationToken.None)).Length);
        var voiceNames = voices.Select(v => ((KokoroVoice)v.EngineVoice!).Voice).ToList();
        Assert.Equal(157, voiceNames.Distinct().Count());
        Assert.Equal(54, voiceNames.Count(KokoroTtsCpp.UsesMultilingualModel));
        Assert.Equal(13, voiceNames.Count(id => id.StartsWith("am_") || id.StartsWith("bm_")));
        Assert.Contains("am_michael", voiceNames);
        Assert.Contains("bm_george", voiceNames);
        Assert.Contains(KokoroTtsCpp.DefaultVoice, voiceNames);
        Assert.Contains("af_maple", voiceNames);
        Assert.Contains("bf_vale", voiceNames);
        Assert.Contains("zf_001", voiceNames);
        Assert.Contains("zm_009", voiceNames);
    }

    [Theory]
    [InlineData("af_maple", false)]
    [InlineData("bf_vale", false)]
    [InlineData("zm_009", false)]
    [InlineData("am_michael", true)]
    [InlineData("bm_george", true)]
    [InlineData("zm_yunyang", true)]
    public void SelectsPackByVoiceId(string id, bool multilingual)
    {
        Assert.Equal(multilingual, KokoroTtsCpp.UsesMultilingualModel(id));
    }

    [Fact]
    public void Missing_UpgradesChineseOnlyInstallAndRetriesTruncatedFiles()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var asset in new[] { KokoroModels.Chinese, KokoroModels.ChineseVoices })
            {
                using var file = File.Create(Path.Combine(folder.FullName, asset.FileName));
                file.SetLength(asset.DownloadSize);
            }

            File.WriteAllBytes(Path.Combine(folder.FullName, KokoroModels.Multilingual.FileName), [1]);
            Assert.Equal(new[] { KokoroModels.Multilingual, KokoroModels.MultilingualVoices }, KokoroModels.Missing(folder.FullName));
            Assert.Equal(353719767, KokoroModels.MissingBytes(folder.FullName));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task DownloadModels_RejectsCorruptDataAndCleansUpTemporaryFiles()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var client = new HttpClient(new CorruptDownloadHandler());
            var service = new KokoroTtsCppDownloadService(client);
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                service.DownloadModels(folder.FullName, null, null, CancellationToken.None));
            Assert.Empty(folder.GetFiles());
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private sealed class CorruptDownloadHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent([1, 2, 3]) });
        }
    }

    [Fact]
    public void ConvertVoices_WritesNativeHeaderAndFloatData()
    {
        using var source = new MemoryStream();
        using (var zip = new ZipArchive(source, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var npy = new BinaryWriter(zip.CreateEntry("am_michael.npy").Open());
            npy.Write((byte)0x93);
            npy.Write("NUMPY\u0001\0"u8);
            npy.Write((ushort)2);
            npy.Write("{}"u8);
            npy.Write(0.75f);
            npy.Write(new byte[510 * 256 * sizeof(float) - sizeof(float)]);
        }

        using var output = new MemoryStream();
        KokoroModels.ConvertVoices(source, output, CancellationToken.None);
        output.Position = 0;
        using var reader = new BinaryReader(output);
        Assert.Equal("VOIC", new string(reader.ReadChars(4)));
        Assert.Equal(1, reader.ReadInt32());
        Assert.Equal(1, reader.ReadInt32());
        Assert.Equal("am_michael", new string(reader.ReadChars(reader.ReadInt32())));
        Assert.Equal(510 * 256, reader.ReadInt32());
        Assert.Equal(510 * 256 * sizeof(float), output.Length - output.Position);
        Assert.Equal(0.75f, reader.ReadSingle());
    }

    [Fact]
    public void Engine_HasNoApiKey_NoRegion_NoModelDropdown()
    {
        var engine = new KokoroTtsCpp();
        Assert.False(engine.HasApiKey);
        Assert.False(engine.HasRegion);
        Assert.False(engine.HasModel);
        Assert.False(engine.HasLanguageParameter);
        Assert.False(engine.HasKeyFile);
    }

    [Fact]
    public void ImportVoice_NotSupported()
    {
        // Kokoro uses fixed pre-trained voice style vectors and cannot clone.
        var engine = new KokoroTtsCpp();
        Assert.False(engine.ImportVoice("anything.wav"));
    }
}
