using System.Collections.Generic;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Tools.BeautifyTimeCodes;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Tools.BeautifyTimeCodes;

/// <summary>
/// Without a video, beautify used a hard-coded 25 fps and ignored the project frame rate set in
/// the toolbar, so 23.976 content was snapped to the wrong frame grid. It must use the project
/// frame rate - the one dragging on the waveform and "Snap all times to frames" use.
/// </summary>
public class BeautifyTimeCodesFrameRateTests
{
    [Theory]
    [InlineData(23.976, 23.976)]
    [InlineData(0, 25)]
    public void Ok_WithoutVideo_SnapsToProjectRateOrFallback(double projectRate, double expectedRate)
    {
        using var _ = new SettingsScope("General.CurrentFrameRate");
        Se.Settings.General.CurrentFrameRate = projectRate;

        var lines = new List<SubtitleLineViewModel>
        {
            new(new Paragraph("First", 1535, 3987), new SubRip()) { Number = 1 },
            new(new Paragraph("Second", 4007, 6499), new SubRip()) { Number = 2 },
        };

        var vm = new BeautifyTimeCodesViewModel(new StubWindowService());
        vm.Initialize(lines, new AudioVisualizer(), string.Empty);

        vm.OkCommand.Execute(null);

        var rows = vm.GetBeautifiedSubtitles();
        Assert.Equal(2, rows.Count);
        foreach (var row in rows)
        {
            foreach (var time in new[] { row.StartTime, row.EndTime })
            {
                var frame = time.TotalSeconds * expectedRate;
                Assert.InRange(Math.Abs(frame - Math.Round(frame)), 0, 0.03);
            }
        }
    }
}
