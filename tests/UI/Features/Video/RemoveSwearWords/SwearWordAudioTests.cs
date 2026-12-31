using System.Buffers.Binary;
using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;
using Nikse.SubtitleEdit.UiLogic.Media;

namespace UITests.Features.Video.RemoveSwearWords;

public class SwearWordAudioTests
{
    private const int Rate = 8000;
    private static readonly PcmFormat Stereo = new(Rate, 2, 0x3, Array.Empty<byte>());
    private static readonly PcmFormat Surround = new(Rate, 6, 0x60F, Array.Empty<byte>()); // 5.1(side), as in AC-3

    private static SpeechToTextCheck.HeardWord Word(string text, double start, double end) => new(text, start, end);

    private static readonly List<SpeechToTextCheck.HeardWord> Heard = new()
    {
        Word("Hi.", 0, 0.4),
        Word("What", 1.0, 1.2), Word("the", 1.2, 1.4), Word("hell,", 1.4, 1.8), Word("you", 2.0, 2.2), Word("bastard!", 2.2, 2.8),
        Word("Sorry.", 9.0, 9.5),
    };

    [Fact]
    public void WaveformReplacement_KeepsFadesAndLongClipsInsideSelection()
    {
        var original = Constant(3, 2, 0.5f);
        var edit = new SwearWordEdit(1, 2, SwearWordAction.Replace)
        {
            IsWaveformReplacement = true, ReferenceStartSeconds = 1, ReferenceEndSeconds = 2,
        };
        var clip = Enumerable.Repeat(-0.5f, Rate + 50).ToArray();
        var patch = AudioPatchBuilder.Build(edit, Stereo, 0, null, original, clip);
        Assert.Equal(Rate, patch.StartFrame);
        Assert.Equal(2 * Rate, patch.EndFrame);
        var result = Apply(original, patch);
        Assert.Equal(0.5f, result[2 * Rate - 1]);
        Assert.InRange(result[2 * Rate], 0.4f, 0.5f);
        Assert.Equal(-0.5f, result[3 * Rate], 4);
        Assert.InRange(result[4 * Rate - 1], 0.4f, 0.5f);
        Assert.Equal(0.5f, result[4 * Rate]);
    }

    [Fact]
    public async Task EmptyDecodedClip_ReportsMutedReplacementEvenWithoutTranscription()
    {
        var edit = new SwearWordEdit(2, 4, SwearWordAction.Replace) { SpokenText = "Heck!" };
        var muted = new List<string>();
        await SwearWordAudioProcessor.ResolveEditAsync(edit, _ => Task.FromResult(Array.Empty<float>()),
            (patch, clip) =>
            {
                Assert.Equal(SwearWordAction.Mute, patch.Action);
                Assert.Null(clip);
            }, muted, TestContext.Current.CancellationToken);
        Assert.Equal("Heck!", Assert.Single(muted));
    }

    [Fact]
    public async Task WaveformReplacement_DoesNotSaveSilenceWhenVerificationFails()
    {
        var edit = new SwearWordEdit(2, 4, SwearWordAction.Replace) { IsWaveformReplacement = true, SpokenText = "Hi" };
        var muted = new List<string>();
        await Assert.ThrowsAsync<SwearWordVoiceCloner.RejectedClipException>(() =>
            SwearWordAudioProcessor.ResolveEditAsync(edit, _ => Task.FromResult(Array.Empty<float>()),
                (_, _) => Assert.Fail(), muted, TestContext.Current.CancellationToken));
        Assert.Empty(muted);
    }

    [Fact]
    public async Task RejectedSentence_RetriesEachWordAndMutesOnlyTheFailedOne()
    {
        var words = "A giant fucking robot with fucking dummy rounds?".Split(' ')
            .Select((text, i) => Word(text, 10 + i, 11 + i)).ToArray();
        var selections = new[]
        {
            new SwearWordSelection(12, 13, SwearWordAction.Replace, "freaking", 2, 2),
            new SwearWordSelection(15, 16, SwearWordAction.Replace, "freaking", 5, 5),
        };
        var sentence = Assert.Single(SwearWordEditPlanner.Plan(selections, words, true));
        Assert.Equal("A giant freaking robot with freaking dummy rounds?", sentence.SpokenText);
        var patches = new List<(double Start, double End, SwearWordAction Action, float[]? Clip)>();
        var muted = new List<string>();
        var goodClip = new[] { 0.4f };
        await SwearWordAudioProcessor.ResolveEditAsync(SwearWordAudioProcessor.Shift(sentence, -10),
            edit => edit.StartSeconds == 5 ? Task.FromResult(goodClip) : throw new SwearWordVoiceCloner.RejectedClipException("Rejected"),
            (edit, clip) => patches.Add((edit.StartSeconds, edit.EndSeconds, edit.Action, clip)),
            muted, TestContext.Current.CancellationToken);

        Assert.Equal(2, patches.Count);
        Assert.Equal((2d, 3d, SwearWordAction.Mute, (float[]?)null), patches[0]);
        Assert.Equal((5d, 6d, SwearWordAction.Replace, goodClip), patches[1]);
        Assert.Equal("freaking", Assert.Single(muted));
    }

    [Fact]
    public async Task NoSpeechAfterRetries_MutesHeckWithoutAborting()
    {
        var edit = new SwearWordEdit(1, 1.5, SwearWordAction.Replace) { SpokenText = "Heck!" };
        var muted = new List<string>();
        var token = TestContext.Current.CancellationToken;
        var takes = 0;
        await SwearWordAudioProcessor.ResolveEditAsync(edit, async word =>
        {
            await SwearWordVoiceCloner.GenerateCheckedClipAsync(word.SpokenText, () => Task.FromResult($"take{++takes}"),
                _ => Task.FromResult(SwearWordVoiceCloner.ClipCheck.NoSpeech), token);
            return new[] { 1f };
        }, (patch, clip) =>
        {
            Assert.Equal(SwearWordAction.Mute, patch.Action);
            Assert.Null(clip);
        }, muted, token);

        Assert.Equal(3, takes);
        Assert.Equal("Heck!", Assert.Single(muted));
    }

    [Fact]
    public async Task FailedEngineOrCancellation_DoesNotMute()
    {
        var edit = new SwearWordEdit(1, 1.5, SwearWordAction.Replace) { SpokenText = "Heck!" };
        Task Run(CancellationToken token) => SwearWordAudioProcessor.ResolveEditAsync(edit,
            _ => throw new InvalidOperationException("Engine failed"), (_, _) => Assert.Fail(), new List<string>(), token);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Run(TestContext.Current.CancellationToken));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(new CancellationToken(true)));
    }

    [Theory]
    [InlineData("Heck!", "Heck Heck Heck.", false)]
    [InlineData("Heck!", "Heck fucking Heck.", true)]
    [InlineData("A freaking robot?", "A fucking robot.", true)]
    [InlineData("A damn freaking robot?", "A giant fucking robot.", true)]
    [InlineData("A damn freaking robot?", "A damn freaking robot.", false)]
    public void Verification_ChecksUnexpectedWords(string requested, string heard, bool expected)
    {
        var matcher = new SwearWordMatcher(new[]
        {
            new SwearWord("fuck*", "freaking", false),
            new SwearWord("damn", "darn", true),
            new SwearWord("heck", "", true),
        }, true);
        Assert.Equal(expected, matcher.HasUnexpectedSwearWord(requested, heard.Split(' ').Select(w => Word(w, 0, 0)).ToArray()));
    }

    [Fact]
    public void Plan_WholeSentence_IsOneEditWithAllItsReplacements()
    {
        var selections = new[]
        {
            new SwearWordSelection(1.35, 1.8, SwearWordAction.Replace, "heck", 3, 3),
            new SwearWordSelection(2.15, 2.8, SwearWordAction.Replace, "rascal", 5, 5),
        };

        var edit = Assert.Single(SwearWordEditPlanner.Plan(selections, Heard, wholeSentences: true));

        Assert.Equal("What the heck, you rascal!", edit.SpokenText);
        Assert.Equal((1.0, 2.8), (edit.StartSeconds, edit.EndSeconds));
        Assert.Equal(3.3, edit.SlotEndSeconds, 3); // silence follows, but it only takes half a second of it
        Assert.Equal("Hi. What the hell, you bastard!", edit.ReferenceText); // the sentence alone is too short
        Assert.Equal((0, 2.8), (edit.ReferenceStartSeconds, edit.ReferenceEndSeconds));
    }

    [Fact]
    public void Plan_SentenceWithAMutedWord_ReplacesOnlyTheWord()
    {
        var selections = new[]
        {
            new SwearWordSelection(1.35, 1.8, SwearWordAction.Replace, "heck", 3, 3),
            new SwearWordSelection(2.15, 2.8, SwearWordAction.Mute, "rascal", 5, 5),
        };

        var edits = SwearWordEditPlanner.Plan(selections, Heard, wholeSentences: true);

        Assert.Equal(new[] { SwearWordAction.Replace, SwearWordAction.Mute }, edits.Select(p => p.Action));
        Assert.Equal("heck", edits[0].SpokenText);
        Assert.Equal((1.35, 1.8, 2.0), (edits[0].StartSeconds, edits[0].EndSeconds, edits[0].SlotEndSeconds));
    }

    [Fact]
    public void Plan_ReplaceWithNothing_IsMute()
    {
        var edits = SwearWordEditPlanner.Plan(new[] { new SwearWordSelection(1.4, 1.8, SwearWordAction.Replace, " ", 3, 3) }, Heard, true);

        Assert.Equal(SwearWordAction.Mute, Assert.Single(edits).Action);
    }

    [Fact]
    public void Plan_RangeMarkedByHand_ClonesTheNearestSpeech()
    {
        var edits = SwearWordEditPlanner.Plan(new[] { new SwearWordSelection(8, 8.5, SwearWordAction.Replace, "gosh", -1, -1) }, Heard, true);

        Assert.Equal("Sorry.", Assert.Single(edits).ReferenceText);
    }

    [Fact]
    public void GetStart_NeverTakesMoreThanHalfTheWordBefore()
    {
        Assert.Equal(1.34, SwearWordEditPlanner.GetStart(Heard, 3, 0.06), 3);
        Assert.Equal(1.3, SwearWordEditPlanner.GetStart(Heard, 3, 0.5), 3);
        Assert.Equal(0, SwearWordEditPlanner.GetStart(Heard, 0, 0.5), 3);
    }

    [Fact]
    public async Task ReadHeader_KeepsTheSpeakerLayout()
    {
        var header = new byte[12 + 8 + 40 + 8];
        "RIFF"u8.CopyTo(header);
        "WAVE"u8.CopyTo(header.AsSpan(8));
        "fmt "u8.CopyTo(header.AsSpan(12));
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(16), 40);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(22), 6);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(24), 48000);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), 0x60F);
        "data"u8.CopyTo(header.AsSpan(60));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(64), uint.MaxValue); // as ffmpeg writes to a pipe

        var format = await PcmFormat.ReadHeaderAsync(new MemoryStream(header), CancellationToken.None);

        Assert.Equal((48000, 6, 0x60Fu), (format.SampleRate, format.Channels, format.ChannelMask));
        Assert.Equal(header, format.Header);
    }

    [Fact]
    public void ChannelGroups_PairLeftAndRightAndLeaveOutLowFrequency()
    {
        Assert.Equal(new[] { new[] { 0, 1 }, new[] { 2 }, new[] { 4, 5 } }, Surround.GetChannelGroups());
        Assert.Equal(new[] { 2 }, Surround.GetVoiceChannels());
        Assert.Equal(new[] { new[] { 0, 1 } }, Stereo.GetChannelGroups());
        Assert.Equal(new[] { new[] { 0 } }, new PcmFormat(Rate, 1, 0, Array.Empty<byte>()).GetChannelGroups());
    }

    private static PcmBuffer Constant(int seconds, int channels, float value) => new(Enumerable.Repeat(value, Rate * seconds * channels).ToArray(), channels);

    private static float[] Apply(PcmBuffer original, params AudioPatch[] patches)
    {
        // In uneven chunks, as they come from ffmpeg.
        var samples = (float[])original.Samples.Clone();
        var patcher = new AudioPatcher(patches, original.Channels);
        for (var i = 0; i < samples.Length; i += 700 * original.Channels)
        {
            patcher.Process(samples.AsSpan(i, Math.Min(700 * original.Channels, samples.Length - i)));
        }

        return samples;
    }

    [Fact]
    public void Mute_LeavesTheBackgroundInTheWordAndTheOriginalEverywhereElse()
    {
        var original = Constant(4, 2, 0.5f);
        var background = Constant(2, 2, 0.1f);
        var edit = new SwearWordEdit(2, 2.5, SwearWordAction.Mute);

        // The window is the second and third second of the track.
        var result = Apply(original, AudioPatchBuilder.Build(edit, Stereo, Rate, background, Constant(2, 2, 0.4f), null));

        Assert.All(result[..(int)(1.99 * Rate * 2)], p => Assert.Equal(0.5f, p));
        Assert.All(result[(2 * Rate * 2)..(int)(2.5 * Rate * 2)], p => Assert.Equal(0.1f, p, 4));
        Assert.All(result[(int)(2.51 * Rate * 2)..], p => Assert.Equal(0.5f, p));
    }

    [Fact]
    public void Mute_WithoutBackground_IsSilence()
    {
        var original = Constant(2, 2, 0.5f);

        var result = Apply(original, AudioPatchBuilder.Build(new SwearWordEdit(0, 1, SwearWordAction.Mute), Stereo, 0, null, original, null));

        Assert.All(result[..(Rate * 2)], p => Assert.Equal(0f, p));
    }

    [Fact]
    public void Beep_ComesFromWhereTheVoiceIs()
    {
        var speech = Constant(2, 6, 0f);
        for (var i = 2; i < speech.Samples.Length; i += 6)
        {
            speech.Samples[i] = 0.1f; // center only
        }

        var patch = AudioPatchBuilder.Build(new SwearWordEdit(0.5, 1, SwearWordAction.Beep), Surround, 0, Constant(2, 6, 0f), speech, null);

        var peaks = Enumerable.Range(0, 6).Select(channel => patch.Samples.Where((_, i) => i % 6 == channel).Max()).ToArray();
        Assert.Equal(0.141f, peaks[2], 2);
        Assert.All(peaks.Where((_, i) => i != 2), p => Assert.Equal(0f, p));
    }

    [Fact]
    public void Replace_HasTheLevelOfTheVoiceItReplacesAndMayRunOn()
    {
        var clip = Enumerable.Range(0, Rate).Select(i => 0.8f * MathF.Sin(i)).ToArray();
        var edit = new SwearWordEdit(0.5, 1, SwearWordAction.Replace) { ReferenceStartSeconds = 0, ReferenceEndSeconds = 2 };

        var patch = AudioPatchBuilder.Build(edit, Stereo, 0, Constant(2, 2, 0f), Constant(2, 2, 0.2f), clip);

        Assert.Equal(0.2 * Math.Sqrt(2), patch.Samples.Max(), 2);
        Assert.True(patch.OriginalGain.Length > clip.Length);
        Assert.Equal(1f, patch.OriginalGain[^1]); // past the word the original is back under it
    }

    [Fact]
    public void Trim_RemovesTheSilenceAroundTheClip()
    {
        var clip = new float[Rate * 3];
        Array.Fill(clip, 0.5f, Rate, Rate);

        Assert.InRange(AudioPatchBuilder.Trim(clip, Rate).Length, Rate, Rate * 1.05);
        Assert.Empty(AudioPatchBuilder.Trim(new float[100], Rate));
    }

    [Theory]
    [InlineData(1.0, 2.0, 1.0)]
    [InlineData(1.2, 1.0, 1.2)]
    [InlineData(5.0, 1.0, 1.6)]
    public void GetTempo_OnlySpeedsUpAndNotTooMuch(double clip, double slot, double expected)
    {
        Assert.Equal(expected, SwearWordAudioProcessor.GetTempo(clip, slot), 3);
    }

    private static readonly FfmpegTrackInfo[] Tracks =
    {
        new() { TrackType = FfmpegTrackType.Video, StreamIndex = 0, TrackInfo = "h264" },
        new() { TrackType = FfmpegTrackType.Audio, StreamIndex = 1, TrackInfo = "aac (LC), 48000 Hz, stereo, fltp, 128 kb/s (default)" },
        new() { TrackType = FfmpegTrackType.Audio, StreamIndex = 2, TrackInfo = "ac3, 48000 Hz, 5.1(side), fltp, 640 kb/s (hearing impaired)" },
        new() { TrackType = FfmpegTrackType.Other, TypeName = "Data", StreamIndex = 3 },
        new() { TrackType = FfmpegTrackType.Subtitle, StreamIndex = 4, TrackInfo = "subrip" },
    };

    [Fact]
    public void Export_ReplacesOnlyTheChosenTrackInItsPlace()
    {
        var tracks = SwearWordVideoExport.GetTracks(Tracks);

        var arguments = SwearWordVideoExport.BuildArguments("in.mkv", "out.mkv", tracks, Tracks[2], 6);

        Assert.Contains("-map 0:0 -map 0:1 -map 1:0 -map 0:4 -c copy -c:2 ac3 -b:2 640k", arguments);
        Assert.Contains("-map_metadata:s:2 0:s:2 -map_metadata:s:3 0:s:4", arguments);
        Assert.Contains("-disposition:2 hearing_impaired", arguments);
    }

    [Theory]
    [InlineData("aac (LC), 48000 Hz, stereo, fltp, 128 kb/s", 2, "a.mp4", "-c:1 aac -b:1 192k")]
    [InlineData("truehd, 48000 Hz, 7.1, s32 (24 bit)", 8, "a.mkv", "-c:1 flac")]
    [InlineData("dts (DTS), 48000 Hz, 5.1(side), fltp, 1536 kb/s", 6, "a.mp4", "-c:1 aac -b:1 960k")]
    [InlineData("pcm_s16le, 48000 Hz, stereo, s16, 1536 kb/s", 2, "a.mov", "-c:1 pcm_s16le")]
    [InlineData("mp2, 48000 Hz, stereo, s16p, 192 kb/s", 2, "a.mpg", "-c:1 mp2 -b:1 192k")]
    [InlineData("vorbis, 48000 Hz, stereo, fltp", 2, "a.webm", "-c:1 libopus -b:1 192k")]
    public void Export_KeepsTheCodecWhereItCan(string trackInfo, int channels, string output, string expected)
    {
        Assert.Equal(expected, SwearWordVideoExport.GetEncoder(output, new FfmpegTrackInfo { TrackInfo = trackInfo }, channels, 1));
    }
}
