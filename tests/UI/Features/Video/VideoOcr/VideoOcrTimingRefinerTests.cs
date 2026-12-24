using Nikse.SubtitleEdit.Features.Video.VideoOcr;

namespace UITests.Features.Video.VideoOcr;

public class VideoOcrTimingRefinerTests
{
    [Fact]
    public void PickTransition_Start_FirstSimilarFrameWins()
    {
        var frames = new List<(double, bool)>
        {
            (1000, false),
            (1040, false),
            (1080, true), // subtitle appears here
            (1120, true),
            (1160, true),
        };

        var refined = VideoOcrTimingRefiner.PickTransition(frames, findStart: true, 40);

        Assert.Equal(1080, refined);
    }

    [Fact]
    public void PickTransition_End_LastSimilarFramePlusOneStep()
    {
        var frames = new List<(double, bool)>
        {
            (1000, true),
            (1040, true), // last frame with the subtitle - it stays visible for one frame
            (1080, false),
            (1120, false),
        };

        var refined = VideoOcrTimingRefiner.PickTransition(frames, findStart: false, 40);

        Assert.Equal(1080, refined);
    }

    [Fact]
    public void PickTransition_NoSimilarFrame_ReturnsNull()
    {
        // A fade or borderline mask: nothing matches, so the coarse time must be kept.
        var frames = new List<(double, bool)>
        {
            (1000, false),
            (1040, false),
        };

        Assert.Null(VideoOcrTimingRefiner.PickTransition(frames, findStart: true, 40));
        Assert.Null(VideoOcrTimingRefiner.PickTransition(frames, findStart: false, 40));
    }

    [Fact]
    public void PickTransition_AllSimilar_StartIsWindowStart_EndIsPastWindow()
    {
        var frames = new List<(double, bool)>
        {
            (1000, true),
            (1040, true),
        };

        Assert.Equal(1000, VideoOcrTimingRefiner.PickTransition(frames, findStart: true, 40));
        Assert.Equal(1080, VideoOcrTimingRefiner.PickTransition(frames, findStart: false, 40));
    }

    [Fact]
    public void PickTransition_EmptyWindow_ReturnsNull()
    {
        var frames = new List<(double, bool)>();

        Assert.Null(VideoOcrTimingRefiner.PickTransition(frames, findStart: true, 40));
        Assert.Null(VideoOcrTimingRefiner.PickTransition(frames, findStart: false, 40));
    }

    // The scan at 5 fps: ffmpeg's "fps" filter rounds to the nearest output frame, so a coarse
    // time is up to 100 ms before or after the real change. These build the 25 fps source
    // frames of the search window for text shown from start to end.
    private const double CoarseStepMs = 200;

    private static List<(double TimeMs, bool IsSimilar)> Frames(double coarseMs, double textStartMs, double textEndMs)
    {
        var (windowStart, windowEnd) = VideoOcrTimingRefiner.GetSearchWindow(coarseMs, CoarseStepMs);
        var frames = new List<(double, bool)>();
        for (var i = 0; i * 40.0 <= windowEnd; i++)
        {
            var time = i * 40.0;
            if (time >= windowStart)
            {
                frames.Add((time, time >= textStartMs && time < textEndMs));
            }
        }

        return frames;
    }

    [Theory]
    [InlineData(40200, 40280)] // off the grid, on the coarse frame before it - was left 80 ms early
    [InlineData(40200, 40200)] // on the grid
    [InlineData(40200, 40120)] // off the grid, on the coarse frame after it
    public void RefineStart_FindsTheRealStart_OnBothSidesOfTheCoarseTime(double coarseMs, double realMs)
    {
        Assert.Equal(realMs, VideoOcrTimingRefiner.RefineStart(coarseMs, 43200, Frames(coarseMs, realMs, 43200), Frames(coarseMs, realMs, 43200)));
    }

    [Theory]
    [InlineData(43200, 43280)]
    [InlineData(43200, 43200)]
    [InlineData(43200, 43120)]
    public void RefineEnd_FindsTheRealEnd_OnBothSidesOfTheCoarseTime(double coarseMs, double realMs)
    {
        Assert.Equal(realMs, VideoOcrTimingRefiner.RefineEnd(40200, coarseMs, Frames(coarseMs, 40200, realMs)));
    }

    [Fact]
    public void RefineEnd_TextStillShownAtTheWindowEnd_KeepsTheCoarseEnd()
    {
        // The scanned range (or the video) stops while the text is on screen.
        Assert.Equal(43200, VideoOcrTimingRefiner.RefineEnd(40200, 43200, Frames(43200, 40200, 99999)));
    }

    [Fact]
    public void Refine_NoMatchingFrame_KeepsTheCoarseTimes()
    {
        var frames = Frames(40200, 99998, 99999);

        Assert.Equal(40200, VideoOcrTimingRefiner.RefineStart(40200, 43200, frames, frames));
        Assert.Equal(40200, VideoOcrTimingRefiner.RefineEnd(39000, 40200, frames));
    }

    [Fact]
    public void Refine_NeverTurnsALineInsideOut()
    {
        Assert.Equal(40200, VideoOcrTimingRefiner.RefineStart(40200, 40240, Frames(40200, 40280, 43200), Frames(40200, 40280, 43200)));
        Assert.Equal(43200, VideoOcrTimingRefiner.RefineEnd(43160, 43200, Frames(43200, 40200, 43120)));
    }

    [Fact]
    public void GetSearchWindow_ReachesHalfAStepPastTheCoarseTime_AndNotBeforeTheVideo()
    {
        Assert.Equal((40000, 40300), VideoOcrTimingRefiner.GetSearchWindow(40200, CoarseStepMs));
        Assert.Equal((0, 200), VideoOcrTimingRefiner.GetSearchWindow(100, CoarseStepMs));
    }

    [Fact]
    public void RefineStart_NearlySimilarFrameBeforeTheFoundStart_DoesNotMoveLater()
    {
        // Bright moving background: the text is there from 40200, but its first frames are just
        // below the threshold.
        Assert.Equal(40200, VideoOcrTimingRefiner.RefineStart(40200, 43200, Frames(40200, 40280, 43200), Frames(40200, 40200, 43200)));
    }
}
