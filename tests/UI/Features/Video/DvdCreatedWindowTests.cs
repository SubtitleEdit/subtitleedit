using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Features.Video.RemuxVideo;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.Media;

namespace UITests.Features.Video;

public class DvdCreatedWindowTests
{
    [AvaloniaTheory]
    [InlineData(DvdOutput.Both)]
    [InlineData(DvdOutput.Iso)]
    [InlineData(DvdOutput.Folder)]
    public void ShowsPublishedOutputsAndTitleFiles(DvdOutput output)
    {
        var project = new DvdProject("The Northern Lights.mp4", Path.GetTempPath(), [])
        {
            Output = output, IsoFileName = "Northern Lights.iso", Wide = true,
        };
        var result = new DvdResult(TimeSpan.FromMinutes(82), 17, 2,
            [new("VIDEO_TS.BUP", 12288), new("VIDEO_TS.IFO", 12288), new("VTS_01_0.BUP", 65536),
             new("VTS_01_0.IFO", 65536), new("VTS_01_1.VOB", 1_073_739_776), new("VTS_01_2.VOB", 892_102_656)],
            output == DvdOutput.Folder ? null : 1_966_800_896);
        var window = new DvdCreatedWindow(project, result, new FolderHelper());
        try
        {
            window.Show();
            var labels = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Equal(output != DvdOutput.Folder, labels.Contains(project.IsoFileName));
            Assert.Contains("VIDEO_TS", labels);
            Assert.Contains("VTS_01_2.VOB", labels);
            Assert.Contains("01:22:00", labels);
            Assert.Contains(labels, t => t != null && t.Contains($"{(double)result.DiscBytes / project.Capacity:P1}"));
        }
        finally
        {
            window.Close();
        }
    }
}
