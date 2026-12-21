using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests;

public class ToolSettingsIsolationTests
{
    private sealed class ToolFixture : TestWithFreshSettings
    {
        protected override void CleanUp()
        {
            // Tool windows write these preferences when they close.
            Se.Settings.Tools.BatchConvert.TargetFormat = "test format";
            Se.Settings.Tools.AudioToText.WhisperModel = "test model";
            Se.Settings.AutoTranslate.AutoTranslateLastTarget = "test target";
        }
    }

    [Fact]
    public void ClosingToolsAndSearching_LeaveThePreviousSessionIntact()
    {
        using var outer = new FreshSettings();
        var tools = Se.Settings.Tools;
        tools.BatchConvert.TargetFormat = "original format";
        tools.AudioToText.WhisperModel = "original model";
        Se.Settings.AutoTranslate.AutoTranslateLastTarget = "original target";
        tools.FindHistory.Add("previous");

        using (new ToolFixture())
        {
            var service = new FindService();
            Assert.Empty(service.SearchHistory);
            Assert.Equal(0, service.FindNext("needle", ["needle"], 0, 0));
            Assert.Contains("needle", service.SearchHistory);
        }

        Assert.Equal("original format", Se.Settings.Tools.BatchConvert.TargetFormat);
        Assert.Equal("original model", Se.Settings.Tools.AudioToText.WhisperModel);
        Assert.Equal("original target", Se.Settings.AutoTranslate.AutoTranslateLastTarget);
        Assert.Equal("previous", Assert.Single(new FindService().SearchHistory));
    }
}
