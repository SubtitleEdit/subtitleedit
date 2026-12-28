using System.Diagnostics;
using System.Runtime.InteropServices;
using Nikse.SubtitleEdit.Core.Cea608;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class ScenaristClosedCaptionsTest
{
    [Fact]
    public async Task WideCueWithoutNativeSkiaSurvivesFinalization()
    {
        // #18139: the failure occurs on the finalizer thread. Run just this test in a
        // fresh process so Skia is uninitialized and a crash cannot kill the test host.
        const string child = "LIBSE_TEST_MISSING_SKIA";
        const string completed = "SCC finalization check passed";
        if (Environment.GetEnvironmentVariable(child) != "1")
        {
            var type = typeof(ScenaristClosedCaptionsTest);
            var start = new ProcessStartInfo("dotnet")
            {
                ArgumentList = { type.Assembly.Location, "-method", $"{type.FullName}.{nameof(WideCueWithoutNativeSkiaSurvivesFinalization)}" },
                Environment = { [child] = "1" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var process = Process.Start(start)!;
            var token = TestContext.Current.CancellationToken;
            var output = process.StandardOutput.ReadToEndAsync(token);
            var error = process.StandardError.ReadToEndAsync(token);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                token.ThrowIfCancellationRequested();
                Assert.Fail($"Child test timed out. {await output}{await error}");
            }

            // The xUnit runner also returns zero when its filter matches no tests.
            var stdout = await output;
            Assert.True(process.ExitCode == 0, stdout + await error);
            Assert.Contains(completed, stdout);
            return;
        }

        var attemptedLoad = false;
        NativeLibrary.SetDllImportResolver(typeof(SkiaSharp.SKFont).Assembly, (name, _, _) =>
        {
            attemptedLoad = true;
            throw new DllNotFoundException(name);
        });
        Configuration.Settings.General.CurrentFrameRate = 29.97;
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("THIS ROW HAS FORTY COLUMNS, 8 TOO MANY..", 3000, 5000));
        var scc = subtitle.ToText(new ScenaristClosedCaptionsDropFrame());

        GC.Collect();
        GC.WaitForPendingFinalizers();

        Assert.True(attemptedLoad);
        Assert.Contains("00:00:03;00", scc);
        Assert.Equal(15f, TextSplitResult.GetWidth("WWW".AsMemory()));
        Console.WriteLine(completed);
    }

    private static Subtitle LoadScc(params string[] timedRows)
    {
        var lines = new List<string> { "Scenarist_SCC V1.0", "" };
        foreach (var row in timedRows)
        {
            lines.Add(row);
            lines.Add(string.Empty);
        }

        var subtitle = new Subtitle();
        new ScenaristClosedCaptions().LoadSubtitle(subtitle, lines, "test.scc");
        return subtitle;
    }

    private static Subtitle LoadSccDropFrame(params string[] timedRows)
    {
        var lines = new List<string> { "Scenarist_SCC V1.0", "" };
        foreach (var row in timedRows)
        {
            lines.Add(row);
            lines.Add(string.Empty);
        }

        var subtitle = new Subtitle();
        new ScenaristClosedCaptionsDropFrame().LoadSubtitle(subtitle, lines, "test.scc");
        return subtitle;
    }

    private static void WithFrameRate(double frameRate, Action action)
    {
        var savedRate = Configuration.Settings.General.CurrentFrameRate;
        try
        {
            Configuration.Settings.General.CurrentFrameRate = frameRate;
            action();
        }
        finally
        {
            Configuration.Settings.General.CurrentFrameRate = savedRate;
        }
    }

    // Lines from the #14703 sample: a whole pop-on caption packed onto one line, the display
    // code (942f) 25 byte pairs in. One pair is sent per frame, so the caption shows at
    // 01:02:40:02, not at the line's 01:02:39:07 - which is what Telestream Switch shows.
    private const string ChatterLine = "01:02:37:14\t9420 9420 94f2 94f2 97a2 97a2 5be9 6e64 e973 f4e9 6ee3 f420 e368 61f4 f4e5 f25d 942c 942c 942f 942f";
    private const string HorsesLine = "01:02:39:07\t9420 9420 94d0 94d0 c2f2 e96e 6720 f468 e520 68ef f273 e573 20f2 ef75 6e64 2c80 9470 9470 f7ef 75ec 6420 79ef 75bf 942c 942c 942f 942f";
    private const string LaughsLine = "01:02:41:10\t9420 9420 9476 9476 5bec 6175 6768 735d 942c 942c 942f 942f";

    [Fact]
    public void PackedPopOnLineDisplaysAtTheEndOfCaptionFrame()
    {
        WithFrameRate(29.97, () =>
        {
            var subtitle = LoadScc(ChatterLine, HorsesLine, LaughsLine, "01:02:42:21\t942c 942c 8080 8080");

            Assert.Equal(3, subtitle.Paragraphs.Count);
            Assert.Equal("01:02:40:02", subtitle.Paragraphs[1].StartTime.ToHHMMSSFF());
            Assert.Contains("Bring the horses", subtitle.Paragraphs[1].Text);
        });
    }

    [Fact]
    public void ClearBeforeDisplayOnTheSameLineEndsThePreviousCaptionAtTheClearFrame()
    {
        WithFrameRate(29.97, () =>
        {
            var subtitle = LoadScc(ChatterLine, HorsesLine, LaughsLine, "01:02:42:21\t942c 942c 8080 8080");

            // 942c is pair 23 of the horses line: 01:02:39:07 + 23 frames.
            Assert.Equal("01:02:40:00", subtitle.Paragraphs[0].EndTime.ToHHMMSSFF());
        });
    }

    [Fact]
    public void StandaloneClearLineEndsTheDisplayedCaption()
    {
        WithFrameRate(29.97, () =>
        {
            var subtitle = LoadScc(
                "01:02:26:20\t9420 9420 94f2 94f2 9723 9723 57e5 a7f2 e520 64ef e96e 6720 61ec f2e9 6768 f42c 2068 7568 bf80 942c 942c 942f 942f",
                "01:02:29:11\t942c 942c 8080 8080",
                "01:02:30:16\t9420 9420 94f2 94f2 9723 9723 d9ef 7520 6861 76e5 20f4 68e5 2067 68f4 2068 ef75 73e5 ae80 942c 942c 942f 942f");

            Assert.Equal(2, subtitle.Paragraphs.Count);
            Assert.Equal("01:02:29:11", subtitle.Paragraphs[0].EndTime.ToHHMMSSFF());
        });
    }

    [Fact]
    public void DoubledControlCodeCountsOnce()
    {
        WithFrameRate(29.97, () =>
        {
            // 942f is pair 5; its redundancy copy at pair 6 must not start a second caption or move the time.
            var subtitle = LoadScc("00:00:10:00\t94ae 94ae 9420 9420 9470 9470 4fcb 942f 942f", "00:00:12:00\t942c 942c");

            Assert.Single(subtitle.Paragraphs);
            Assert.Equal("00:00:10:07", subtitle.Paragraphs[0].StartTime.ToHHMMSSFF());
            Assert.Equal("00:00:12:00", subtitle.Paragraphs[0].EndTime.ToHHMMSSFF());
        });
    }

    [Fact]
    public void FrameOffsetRollsOverAtTheFrameRate()
    {
        WithFrameRate(29.97, () =>
        {
            var subtitle = LoadScc("00:00:59:27\t9420 9420 9470 9470 4fcb 942f 942f", "00:01:05:00\t942c 942c");

            Assert.Equal("00:01:00:02", subtitle.Paragraphs[0].StartTime.ToHHMMSSFF());
        });

        WithFrameRate(25, () =>
        {
            var subtitle = LoadScc("00:00:59:22\t9420 9420 9470 9470 4fcb 942f 942f", "00:01:05:00\t942c 942c");

            Assert.Equal("00:01:00:02", subtitle.Paragraphs[0].StartTime.ToHHMMSSFF());
        });
    }

    [Fact]
    public void DropFrameOffsetSkipsTheTwoDroppedFrameNumbers()
    {
        WithFrameRate(29.97, () =>
        {
            var subtitle = LoadSccDropFrame("00:00:59;27\t9420 9420 9470 9470 4fcb 942f 942f", "00:01:05;00\t942c 942c");

            // Five pairs after frame 1797 is frame 1802 (00:01:00;04).
            Assert.Equal(60127, subtitle.Paragraphs[0].StartTime.TotalMilliseconds);
            Assert.Equal(64998, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);
        });
    }

    [Theory]
    [InlineData(3500, "00:00:03;15", 3504)]
    [InlineData(59000, "00:00:58;28", 58992)]
    [InlineData(60000, "00:00:59;28", 59993)]
    [InlineData(60027, "00:00:59;29", 60027)]
    [InlineData(60060, "00:01:00;02", 60060)]
    [InlineData(301000, "00:05:01;01", 301001)]
    [InlineData(600000, "00:10:00;00", 599999)]
    [InlineData(3600000, "01:00:00;00", 3599996)]
    [InlineData(360000000, "100:00:00;11", 360000007)]
    [InlineData(35996400000L, "9999:00:35;29", 35996400006L)]
    public void DropFrameUsesNearestNtscFrameRegardlessOfProjectRate(long start, string label, long expected)
    {
        foreach (var rate in new[] { 23.976, 25, 29.97, 59.94 })
        {
            WithFrameRate(rate, () =>
            {
                var format = new ScenaristClosedCaptionsDropFrame();
                var subtitle = new Subtitle();
                subtitle.Paragraphs.Add(new Paragraph("AB", start, start + 2000));
                var scc = format.ToText(subtitle, "test");
                Assert.Contains(label + "\t942f 942f", scc);
                var loaded = new Subtitle();
                format.LoadSubtitle(loaded, scc.SplitToLines(), "test.scc");
                Assert.Equal(expected, Assert.Single(loaded.Paragraphs).StartTime.TotalMilliseconds);
                Assert.Equal(scc, format.ToText(loaded, "test"));
            });
        }
    }

    [Theory]
    [InlineData(60060, "00:00:59;19", "00:01:00;02", "00:01:00;04")]
    [InlineData(599999, "00:09:59;19", "00:10:00;00", "00:10:00;02")]
    public void DropFrameSchedulesLoadAndClearAcrossMinutes(int start, string load, string display, string clear)
    {
        // Nine load pairs and two spare frames precede the flip. Both copies of
        // the flip must fit before the clear, even for a one-millisecond cue.
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("AB", start, start + 1));
        var scc = subtitle.ToText(new ScenaristClosedCaptionsDropFrame());
        Assert.Contains(load + "\t94ae 94ae", scc);
        Assert.Contains(display + "\t942f 942f", scc);
        Assert.Contains(clear + "\t942c 942c", scc);
    }

    [Theory]
    [InlineData("00:01:00;00")]
    [InlineData("00:01:00;01")]
    [InlineData("00:01:00;02")]
    public void DropFrameNormalizesSkippedLabelsBeforeCountingPairs(string label)
    {
        var subtitle = LoadSccDropFrame("00:00:59;00\t9420 9420 9470 9470 4fcb",
            label + "\t8080 942f 942f", "00:01:05;00\t942c 942c");
        Assert.Equal(60093, Assert.Single(subtitle.Paragraphs).StartTime.TotalMilliseconds);
    }

    [Fact]
    public void DropFramePreservesFrameIdentityOnSmpteClock()
    {
        WithFrameRate(29.97, () =>
        {
            var saved = Configuration.Settings.General.CurrentVideoIsSmpte;
            try
            {
                Configuration.Settings.General.CurrentVideoIsSmpte = true;
                var format = new ScenaristClosedCaptionsDropFrame();
                var subtitle = new Subtitle();
                subtitle.Paragraphs.Add(new Paragraph("AB", 3600000, 3602000));
                var scc = format.ToText(subtitle, "test");
                Assert.Contains("01:00:03;18\t942f 942f", scc);
                var loaded = new Subtitle();
                format.LoadSubtitle(loaded, scc.SplitToLines(), "test.scc");
                Assert.Equal(3600000, Assert.Single(loaded.Paragraphs).StartTime.TotalMilliseconds);
            }
            finally
            {
                Configuration.Settings.General.CurrentVideoIsSmpte = saved;
            }
        });
    }

    [Fact]
    public void FrameFieldIsNotCappedAt999Milliseconds()
    {
        // A 29.97 file loaded at 23.976: frame 28 is a real time past the second, not 999 ms.
        WithFrameRate(23.976, () =>
        {
            var subtitle = LoadScc("00:00:00:00\t9420 9420 9470 9470 4fcb", "00:00:00:28\t942f 942f", "00:00:04:00\t942c 942c");

            Assert.Equal(1168, subtitle.Paragraphs[0].StartTime.TotalMilliseconds, 0);
        });
    }

    [Fact]
    public void ImportValidCaption()
    {
        // "OK" encoded with CEA-608 odd parity: O = 4f, K = cb (0x4b with the parity bit set).
        var subtitle = LoadScc(
            "00:00:00:00\t94ae 94ae 9420 9420 9470 9470 4fcb 942f 942f",
            "00:00:04:00\t942c 942c");

        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("OK", HtmlUtil.RemoveHtmlTags(subtitle.Paragraphs[0].Text, true));
    }

    [Fact]
    public void DoesNotEmitRawCea608BytesAsText()
    {
        // Synthetic repro from issue #11341: a row of raw CEA-608 data words (no proper
        // positioning codes) used to be decoded byte-pair-by-byte-pair into one long line of
        // mojibake and emitted as a subtitle cue. It must be rejected instead.
        var subtitle = LoadScc(
            "00:00:00:00\t94ae 94ae 9420 9420 9470 9470 4fcb 942f 942f",
            "00:00:04:00\t942c 942c",
            "00:00:25:00\t94ae 94ae 9420 9420 e640 e640 f06d 4250 20f0 6e52 f0f0 f750 2050 d061 5050 e53e f0c0 e550 e2f2 4f20 e262 5256 e0e5 f0e6 e2c0 402c 48e9 3068 c076 52d6 f0e0 e320 fe60 5020 de50 e020 f6e0 5020 5e60 e0e0 d061 de50 5252 ff70 4050 61e6 40c0 e942 e640 5ec0 52e6 4040 af20 9137 9137 e0e0 50f2 ff70 4050 61e6 40c0 e942 e640 ff70 4050 61e6 40c0 e942 e640 942f 942f",
            "00:45:36:04\t942c 942c");

        // Only the single valid caption survives; the bogus 608-data row is dropped.
        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("OK", HtmlUtil.RemoveHtmlTags(subtitle.Paragraphs[0].Text, true));
        Assert.DoesNotContain(subtitle.Paragraphs, p => p.Text.Contains("f@"));
    }

    [Fact]
    public void KeepsLongCaptionWithPositioningCode()
    {
        // A genuine two-row caption whose decoded text happens to exceed 32 characters (because
        // the decoder does not always re-insert the line break) must still be kept: it has a
        // Preamble Address Code (1340 / 13e0), so it is real caption text, not raw 608 data.
        var subtitle = LoadScc(
            "00:00:25:00\t94ae 94ae 9420 9420 1340 1340 9723 9723 cec1 5252 c154 4f52 ba20 616e 6420 68e9 7320 e6f2 e9e5 6e64 732c 13e0 13e0 9723 9723 2073 f4ef 7020 e9ec ece5 6794 2c94 2c61 ec20 e9e3 e520 e6e9 7368 e5f2 6de5 6e80 94d6 94d6 20e3 efec 64ae aeae 942f 942f",
            "00:45:36:04\t942c 942c");

        Assert.Single(subtitle.Paragraphs);
        var text = HtmlUtil.RemoveHtmlTags(subtitle.Paragraphs[0].Text, true);
        Assert.Contains("NARRATOR", text);
        Assert.Contains("illegal ice fishermen", text);
    }

    [Fact]
    public void PreambleAddressCodesProduceLineBreaks()
    {
        // Issue #9803: row-positioning Preamble Address Codes (916e, 92ce, ...) were decoded as
        // stray letters ("n"/"N") instead of line breaks, e.g. "NARRADOR:nAsh y sus amigosN...".
        var subtitle = LoadScc(
            "00:00:25:00\t9420 9420 91d0 91d0 cec1 5252 c1c4 4f52 ba80 916e 916e c173 6820 7920 7375 7320 616d e967 ef73 92ce 92ce e3ef 6ef4 e96e e061 6e20 7375 2076 e961 eae5 942c 942c 942f 942f",
            "00:45:36:04\t942c 942c");

        Assert.Single(subtitle.Paragraphs);
        var lines = HtmlUtil.RemoveHtmlTags(subtitle.Paragraphs[0].Text, true).SplitToLines();
        Assert.Equal(new[] { "NARRADOR:", "Ash y sus amigos", "continúan su viaje" }, lines);
        Assert.DoesNotContain("amigosN", subtitle.Paragraphs[0].Text);
        Assert.DoesNotContain(":n", subtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void KeepsLongCaptionWithParityStrippedPositioningCode()
    {
        // PAC row codes also appear parity-stripped (11/12/14/17, e.g. 1140) in some files. Such a
        // row must be recognized as positioned caption text and kept even when its single decoded
        // line exceeds 32 characters - not mistaken for a raw 608 data row and dropped.
        var aaaa = string.Concat(Enumerable.Repeat("c1c1 ", 20)); // 40 x 'A'
        var subtitle = LoadScc(
            $"00:00:25:00\t94ae 94ae 9420 9420 1140 1140 {aaaa}942f 942f",
            "00:45:36:04\t942c 942c");

        Assert.Single(subtitle.Paragraphs);
        Assert.Equal(new string('A', 40), HtmlUtil.RemoveHtmlTags(subtitle.Paragraphs[0].Text, true));
    }

    [Fact]
    public void ItalicPreambleAddressCodeProducesItalic()
    {
        // Issue #9803: italics are carried by italic-style PACs (916e, 92ce, ...), not by mid-row
        // codes. "NARRADOR:" (regular PAC 91d0) stays regular; the next rows (916e/92ce) are italic.
        var subtitle = LoadScc(
            "00:00:25:00\t9420 9420 91d0 91d0 cec1 5252 c1c4 4f52 ba80 916e 916e c173 6820 7920 7375 7320 616d e967 ef73 92ce 92ce e3ef 6ef4 e96e e061 6e20 7375 2076 e961 eae5 942c 942c 942f 942f",
            "00:45:36:04\t942c 942c");

        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("{\\an7}NARRADOR:" + Environment.NewLine + "<i>Ash y sus amigos" + Environment.NewLine + "continúan su viaje</i>",
            subtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void DecodesMusicNoteSplitAcrossWordBoundary()
    {
        // Issue #9803: a trailing " ♪" can arrive byte-misaligned as "2091 3780" (space + the note
        // code 9137 split over two words + 80 padding). It must decode to ♪, not "7".
        var subtitle = LoadScc(
            "00:00:25:00\t9420 9420 946e 946e 9137 9137 2045 ec20 6d75 6e64 ef20 f175 e9e5 f2ef 2076 e5f2 2091 3780 942c 942c 942f 942f",
            "00:45:36:04\t942c 942c");

        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("<i>♪ El mundo quiero ver ♪</i>", subtitle.Paragraphs[0].Text);
        Assert.DoesNotContain("7", subtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void DecodesAlignedMusicNotes()
    {
        // The common case: both notes byte-aligned as full 9137 words must keep working.
        var subtitle = LoadScc(
            "00:00:25:00\t9420 9420 946e 946e 9137 9137 20c4 e520 d075 e562 ecef 20d0 61ec e5f4 6120 73ef 7920 9137 9137 942c 942c 942f 942f",
            "00:45:36:04\t942c 942c");

        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("<i>♪ De Pueblo Paleta soy ♪</i>", subtitle.Paragraphs[0].Text);
    }

    private static string SaveScc(string text)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 1000, 3000));
        var scc = new ScenaristClosedCaptions().ToText(subtitle, "test");
        return scc.SplitToLines().First(line => line.Contains("9420")).Trim();
    }

    private static string SaveAndReloadScc(string text)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 1000, 3000));
        var format = new ScenaristClosedCaptions();
        var reloaded = new Subtitle();
        format.LoadSubtitle(reloaded, format.ToText(subtitle, "test").SplitToLines(), "test.scc");
        return reloaded.Paragraphs.Count == 0 ? string.Empty : reloaded.Paragraphs[0].Text;
    }

    [Theory]
    [InlineData("A")]
    [InlineData("AB")]
    public void WritesCea608CharactersInEitherBytePosition(string prefix)
    {
        // The decoder masks parity and accepts a missing repeat, so check the wire bytes too.
        for (var index = 0x20; index <= 0xcf; index++)
        {
            var text = prefix + CcRow.GetCharForByte(index) + "D";
            var words = SaveScc(text).Split('\t')[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var bytes = Convert.FromHexString(string.Concat(words));
            foreach (var b in bytes)
            {
                Assert.True(System.Numerics.BitOperations.PopCount(b) % 2 == 1, $"Even parity in {text}: {b:x2}");
            }

            for (var i = 0; i < words.Length; i++)
            {
                if ((bytes[i * 2] & 0x70) == 0x10)
                {
                    Assert.True(i + 1 < words.Length && words[i] == words[i + 1], $"Missing repeat in {text}: {words[i]}");
                    i++;
                }
            }

            var parser = new CcDataC608Parser();
            var decoded = string.Empty;
            parser.DisplayScreen = data => decoded = SerializedScreenText.GetText(data.Screen).Trim();
            parser.AddData(1000, Array.ConvertAll(bytes, b => (int)b));
            parser.AddData(2000, new[] { 0x94, 0x2f, 0x94, 0x2f });
            parser.AddData(3000, new[] { 0x94, 0x2c, 0x94, 0x2c });
            Assert.Equal(text, decoded);
            Assert.Equal(text, SaveAndReloadScc(text));
        }
    }

    [Theory]
    [InlineData("AB’D", "c1c2 a780 9229 9229 c480")]
    [InlineData("A’D", "c1a7 9229 9229 c480")]
    [InlineData("AB*D", "c1c2 2080 92a8 92a8 c480")]
    [InlineData("®°½¿¢", "91b0 91b0 9131 9131 9132 9132 91b3 91b3 91b5 91b5")]
    public void WritesPaddedFallbacksAndRepeatedSpecialCharacters(string text, string expected)
    {
        Assert.Contains(expected, SaveScc(text));
    }

    [Theory]
    [InlineData("aàaâeèeêiîoôuû")]
    [InlineData("Aàaèaê")]
    [InlineData("®®©©**’‘¥ø")]
    public void PreservesAdjacentSpecialAndExtendedCharacters(string text)
    {
        Assert.Equal(text, SaveAndReloadScc(text));
    }

    [Fact]
    public void WritesAliasesUsingCea608Glyphs()
    {
        Assert.Equal("A∼━█D", SaveAndReloadScc("A~—■D"));
    }

    [Fact]
    public void WritesColorAsMidRowCode()
    {
        // Issue #14239: the writer only knew "<i>", so a color tag was encoded letter by letter
        // and showed up on screen as "<font color=...". Yellow is the mid-row code 912a, and
        // going back to white after it is 9120 (control codes are always sent twice).
        var scc = SaveScc("-- <font color=\"yellow\">Captions by VITAC</font> --");

        Assert.Contains("912a 912a", scc);
        Assert.Contains("9120 9120", scc);
        Assert.Equal("-- <font color=\"Yellow\">Captions by VITAC</font> --", SaveAndReloadScc("-- <font color=\"yellow\">Captions by VITAC</font> --"));
    }

    [Fact]
    public void WritesWebVttColorClassAsMidRowCode()
    {
        // WebVTT color classes are kept as they are when a .vtt file is loaded, so they reach
        // the SCC writer as "<c.yellow>" instead of "<font color=...>".
        Assert.Contains("912a 912a", SaveScc("<c.yellow>Captions by VITAC</c>"));
        Assert.Equal("<font color=\"Yellow\">Captions by VITAC</font>", SaveAndReloadScc("<c.yellow>Captions by VITAC</c>"));
    }

    [Theory]
    [InlineData("white", "9120")]
    [InlineData("green", "91a2")]
    [InlineData("blue", "91a4")]
    [InlineData("cyan", "9126")]
    [InlineData("red", "91a8")]
    [InlineData("yellow", "912a")]
    [InlineData("magenta", "912c")]
    [InlineData("#00FF00", "91a2")]     // hex spelling
    [InlineData("#104010", "91a2")]     // a dark green is still green
    [InlineData("#808080", "9120")]     // gray is nearest to white
    [InlineData("black", "9120")]       // CEA-608 has no black foreground - stay white
    [InlineData("chucknorris", "9120")] // not a color at all
    public void WritesAllCea608Colors(string color, string expectedCode)
    {
        var scc = SaveScc("Hi <font color=\"" + color + "\">there</font>");

        if (expectedCode == "9120")
        {
            Assert.DoesNotContain("91a2", scc);
            Assert.DoesNotContain("912a", scc);
        }
        else
        {
            Assert.Contains(expectedCode + " " + expectedCode, scc);
        }
    }

    [Fact]
    public void DoesNotWriteTagsAsText()
    {
        // Any tag with no CEA-608 equivalent must be dropped, not encoded letter by letter.
        foreach (var text in new[] { "<b>Hello</b>", "<ruby>Hello</ruby>", "<v Fred>Hello</v>", "<font face=\"Arial\">Hello</font>" })
        {
            var scc = SaveScc(text);

            Assert.DoesNotContain("bc", scc); // "<" with odd parity
            Assert.DoesNotContain("3e", scc); // ">"
            Assert.Equal("Hello", SaveAndReloadScc(text));
        }
    }

    [Fact]
    public void KeepsLessThanSignInText()
    {
        // ...but a stray "<" is text, not a tag ("bc" is "<" with odd parity, "3e" is ">").
        var scc = SaveScc("a < b > c");

        Assert.Contains("bc", scc);
        Assert.Contains("3e", scc);
        Assert.Equal("a < b > c", SaveAndReloadScc("a < b > c"));
    }

    [Fact]
    public void ItalicsWinsOverColor()
    {
        // CEA-608 encodes italics in the same slot as the colors - colored italics do not exist,
        // so the color inside an italic run is dropped instead of ending the italics.
        var scc = SaveScc("<i>Italic <font color=\"yellow\">yellow</font></i>");

        Assert.Contains("91ae 91ae", scc);
        Assert.DoesNotContain("912a", scc);
        Assert.Equal("<i>Italic yellow</i>", SaveAndReloadScc("<i>Italic <font color=\"yellow\">yellow</font></i>"));
    }

    [Fact]
    public void ReopensColorOnEveryRow()
    {
        // A Preamble Address Code resets the row to white, so a color spanning two lines must be
        // written again on the second row.
        var scc = SaveScc("<font color=\"yellow\">Line one" + Environment.NewLine + "line two</font>");

        Assert.Equal(2, scc.Split(new[] { "912a 912a" }, StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public void CenteringCountsMidRowCodeCells()
    {
        // A mid-row code takes a screen cell (it shows as a space), so a line with a color and a
        // reset in it is two cells wider than its text and must be indented two cells less:
        // 24 characters center on column 4 (the row 15 code 94f2), 24 + 2 on column 0 + tab 3.
        Assert.Contains("94f2 94f2", SaveScc("Twenty four characters!!"));
        Assert.Contains("9470 9470 9723 9723", SaveScc("<font color=\"yellow\">Twenty four</font> characters!!"));
    }

    [Fact]
    public void LongColoredLineStaysOnTheRow()
    {
        // The 32 characters plus the mid-row code do not fit the row - do not fall back to a
        // right-hand column (the old negative indent picked column 28).
        var scc = SaveScc("<font color=\"yellow\">12345678901234567890123456789012</font>");

        Assert.Contains("9470 9470", scc); // row 15, column 0
        Assert.DoesNotContain("94fe", scc); // row 15, column 28
    }

    // #16038: every caption's load was placed "pre-roll" frames before its start without
    // looking at the caption before it, so timecodes went backwards and a load (which starts
    // with 94ae, erase non-displayed memory) could wipe the previous caption before its 942f.
    [Fact]
    public void SaveKeepsTimelineMonotonicAndLoadsAfterPreviousDisplay()
    {
        WithFrameRate(29.97, () =>
        {
            var format = new ScenaristClosedCaptionsDropFrame();
            var subtitle = new Subtitle();
            format.LoadSubtitle(subtitle, File.ReadAllLines(Path.Combine("Files", "scc_16038_pop_on.scc")).ToList(), "scc_16038_pop_on.scc");
            Assert.Equal(73, subtitle.Paragraphs.Count);

            var scc = format.ToText(subtitle, "test");
            var lines = scc.SplitToLines().Where(l => l.Contains('\t')).ToList();
            var previousEnd = -1;
            var displayEnd = -1;
            foreach (var line in lines)
            {
                var parts = line.Split('\t');
                var frame = LabelToFrame(parts[0]);
                var codes = parts[1].Split(' ');
                Assert.True(frame >= previousEnd, $"Line overlaps or goes back in time: {line}");
                if (codes[0] == "94ae")
                {
                    Assert.True(frame >= displayEnd, $"Load before the previous caption was displayed: {line}");
                }

                if (codes[0] == "942f")
                {
                    displayEnd = frame + codes.Length;
                }

                previousEnd = frame + codes.Length;
            }

            var reloaded = new Subtitle();
            format.LoadSubtitle(reloaded, scc.SplitToLines(), "test.scc");
            Assert.Equal(subtitle.Paragraphs.Count, reloaded.Paragraphs.Count);
            for (var i = 0; i < subtitle.Paragraphs.Count; i++)
            {
                Assert.Equal(Utilities.UnbreakLine(subtitle.Paragraphs[i].Text), Utilities.UnbreakLine(reloaded.Paragraphs[i].Text));
            }
        });
    }

    [Fact]
    public void SaveDropsClearWhenNextCaptionFollowsDirectly()
    {
        WithFrameRate(30, () =>
        {
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("One", 1000, 1967));
            subtitle.Paragraphs.Add(new Paragraph("Two", 2000, 3000));
            var scc = new ScenaristClosedCaptions().ToText(subtitle, "test");

            Assert.Equal(1, scc.Split(new[] { "942c 942c" }, StringSplitOptions.None).Length - 1);
        });
    }

    [Fact]
    public void SaveKeepsClearBetweenCaptionsWithGap()
    {
        WithFrameRate(30, () =>
        {
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("One", 1000, 2000));
            subtitle.Paragraphs.Add(new Paragraph("Two", 4000, 5000));
            var format = new ScenaristClosedCaptions();
            var scc = format.ToText(subtitle, "test");

            Assert.Equal(2, scc.Split(new[] { "942c 942c" }, StringSplitOptions.None).Length - 1);
            Assert.Contains("00:00:02:00\t942c 942c", scc);
            var reloaded = new Subtitle();
            format.LoadSubtitle(reloaded, scc.SplitToLines(), "test.scc");
            Assert.Equal(2, reloaded.Paragraphs.Count);
            Assert.Equal(1000, reloaded.Paragraphs[0].StartTime.TotalMilliseconds, 0);
            Assert.Equal(2000, reloaded.Paragraphs[0].EndTime.TotalMilliseconds, 0);
            Assert.Equal(4000, reloaded.Paragraphs[1].StartTime.TotalMilliseconds, 0);
        });
    }

    private static int LabelToFrame(string timeCode)
    {
        var arr = timeCode.Split(':', ';');
        var minutes = int.Parse(arr[0]) * 60 + int.Parse(arr[1]);
        var skipped = 2 * (minutes - minutes / 10);
        return (minutes * 60 + int.Parse(arr[2])) * 30 + int.Parse(arr[3]) - skipped;
    }
}

public class ScenaristClosedCaptionsFormatLimitsTest
{
    [Fact]
    public void FormatLimits_Are32CharsAnd4Lines()
    {
        var limits = new ScenaristClosedCaptions().FormatLimits;
        Assert.NotNull(limits);
        Assert.Equal(32, limits!.MaxCharactersPerLine);
        Assert.Equal(4, limits.MaxLines);
    }

    [Fact]
    public void GetViolatingParagraphNumbers_FlagsLongLinesAndTooManyLines_IgnoringTags()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Short line", 0, 1000));
        subtitle.Paragraphs.Add(new Paragraph("This merged line is well over thirty-two chars", 1000, 2000));
        subtitle.Paragraphs.Add(new Paragraph("<i>Tags do not count toward 32</i>", 2000, 3000));
        subtitle.Paragraphs.Add(new Paragraph("1\r\n2\r\n3\r\n4\r\n5", 3000, 4000));

        var violating = new ScenaristClosedCaptions().FormatLimits!.GetViolatingParagraphNumbers(subtitle);

        Assert.Equal(new List<int> { 2, 4 }, violating);
    }

    [Fact]
    public void FormatLimits_DefaultIsNull()
    {
        Assert.Null(new SubRip().FormatLimits);
    }
}
