using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.Features.Tools.MarkupRepair;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Dictionaries;
using Nikse.SubtitleEdit.UiLogic.BatchConvert;

namespace UITests.Features.Tools.MarkupRepair;

public class FixMarkupTests
{
    [AvaloniaFact]
    public void PreviewLinksRelatedRowsAndAppliesOnlySelectedChanges()
    {
        var original = Se.Settings.Tools.BatchConvert.FixMarkup;
        var vm = new FixMarkupViewModel();
        var window = new FixMarkupWindow(vm);
        try
        {
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("<i>first", 0, 900));
            subtitle.Paragraphs.Add(new Paragraph("second</i>", 1000, 1900));
            subtitle.Paragraphs.Add(new Paragraph("<b></b>last", 2000, 2900));
            vm.Options.Load(MarkupFixes.Default);
            vm.Initialize(subtitle);
            window.Show();
            Assert.Equal(2, vm.Rows.Count);
            Dispatcher.UIThread.RunJobs();
            var checks = window.GetVisualDescendants().OfType<CheckBox>()
                .Where(c => c.DataContext is MarkupRow).ToList();
            Assert.Equal(2, checks.Count);
            checks.Single(c => ReferenceEquals(c.DataContext, vm.Rows[0])).IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            Assert.All(checks, c => Assert.False(c.IsChecked));
            Assert.False(vm.Rows[1].Selection.IsSelected);
            vm.Options.RemoveEmptyTags = true;
            Assert.Equal(3, vm.Rows.Count);
            Assert.Equal("<b></b>last", subtitle.Paragraphs[2].Text);
            vm.OkCommand.Execute(null);
            Assert.True(vm.OkPressed);
            Assert.Equal(["<i>first", "second</i>", "last"], vm.FixedSubtitle.Paragraphs.Select(p => p.Text));
            Assert.True(Se.Settings.Tools.BatchConvert.FixMarkup.HasFlag(MarkupFixes.RemoveEmptyTags));
        }
        finally
        {
            window.Close();
            Se.Settings.Tools.BatchConvert.FixMarkup = original;
        }
    }

    [Theory]
    [InlineData(MarkupFixes.None, "<i>First", "Second</i>")]
    [InlineData(MarkupFixes.BalanceTags, "<i>First</i>", "<i>Second</i>")]
    public async Task BatchConvertRoundTripWithoutCommonErrors(MarkupFixes fixes, string first, string second)
    {
        var ct = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("se-markup");
        try
        {
            var file = Path.Combine(directory.FullName, "test.srt");
            await File.WriteAllTextAsync(file, "1\n00:00:01,000 --> 00:00:02,000\n<i>First\n\n2\n00:00:03,000 --> 00:00:04,000\nSecond</i>\n", ct);
            var item = new BatchConvertItem(file, new FileInfo(file).Length, SubRip.NameOfFormat, Subtitle.Parse(file));
            var converter = new BatchConverter(null!, null!, new SeNamesList());
            converter.Initialize(new BatchConvertConfig
            {
                SaveInSourceFolder = true,
                Overwrite = true,
                TargetFormatName = SubRip.NameOfFormat,
                FixMarkup = fixes,
            });
            await converter.Convert(item, ct);
            var output = Subtitle.Parse(file);
            Assert.Equal([first, second], output.Paragraphs.Select(p => p.Text));
            Assert.Equal(3000, output.Paragraphs[1].StartTime.TotalMilliseconds);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
