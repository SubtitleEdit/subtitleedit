using System.Text.Json;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Files.FormatProperties.TimedTextImsc11Properties;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using System.Xml.Linq;

namespace UITests.Features.Files;

public class ImscRegionEditorTests
{
    [AvaloniaFact]
    public void FreshSubtitleHasNineRegionsAndCancelLeavesItAlone()
    {
        var subtitle = new Subtitle();
        var header = subtitle.Header;
        var vm = new TimedTextImsc11PropertiesViewModel();
        vm.Initialize(subtitle);
        var window = new TimedTextImsc11PropertiesWindow(vm);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(9, vm.Editor.Regions.Count);
            Assert.Equal("region.bottomCenter", vm.Editor.Selected?.Id);
            vm.Editor.Update(vm.Editor.Selected! with { Y = 68.125m, Height = 20 });
            vm.Editor.Name = "Letterbox";
            vm.Editor.SavePresetCommand.Execute(null);
            Assert.Contains(vm.Editor.Presets, p => p.Name == "Letterbox");
            if (Environment.GetEnvironmentVariable("SHOT_DIR") is { Length: > 0 } dir)
            {
                for (var i = 0; i < 5; i++)
                {
                    Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                }

                using var frame = window.CaptureRenderedFrame()!;
                frame.Save(Path.Combine(dir, "imsc-region-properties.png"), PngBitmapEncoderOptions.Default);
            }

            vm.CancelCommand.Execute(null);
            Assert.Equal(header, subtitle.Header);
            Assert.DoesNotContain(Se.Settings.Formats.TimedTextImsc11Presets, p => p.Name == "Letterbox");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void PresetRestoresLayoutAndDefaultAcrossFiles()
    {
        var first = new TimedTextImsc11PropertiesViewModel();
        first.Initialize(new Subtitle());
        first.SelectedDefaultRegion = "region.topCenter";
        var editor = first.Editor;
        editor.Update(editor.Selected! with { X = 5, Width = 95.1m });
        editor.Name = "Full frame";
        editor.SavePresetCommand.Execute(null);
        Assert.Null(editor.Preset);
        editor.Update(editor.Selected! with { Width = 90, Y = 68.125m, Height = 20, DisplayAlign = "center" });
        editor.SavePresetCommand.Execute(null);
        var other = new TimedTextImsc11PropertiesViewModel();
        other.Initialize(new Subtitle());
        var settings = new Se();
        settings.Formats.TimedTextImsc11Presets = [editor.Preset!];
        var json = JsonSerializer.Serialize(settings, SeJsonContext.Default.Se);
        var loaded = JsonSerializer.Deserialize(json, SeJsonContext.Default.Se)!;
        other.Editor.Preset = Assert.Single(loaded.Formats.TimedTextImsc11Presets);
        other.Editor.ApplyPresetCommand.Execute(null);
        Assert.Equal("region.topCenter", other.SelectedDefaultRegion);
        Assert.Equal(editor.Regions.ToArray(), other.Editor.Regions.ToArray());
        editor.DeletePresetCommand.Execute(null);
        Assert.Null(editor.Preset);
        Assert.DoesNotContain(editor.Presets, p => p.Name == "Full frame");
    }

    [AvaloniaFact]
    public void PresetCreatesMissingHeadAndKeepsTheNewRegionOnSave()
    {
        const string xml = """
            <tt xmlns="http://www.w3.org/ns/ttml"><body><div/></body></tt>
            """;
        var vm = new TimedTextImsc11PropertiesViewModel();
        var sub = new Subtitle { Header = xml };
        vm.Initialize(sub);
        var custom = new SeImscRegion("custom", 10, 70, 80, 20, "after", "center");
        vm.Editor.Preset = new SeImscRegionPreset("Demo", custom.Id, [custom]);
        vm.Editor.ApplyPresetCommand.Execute(null);
        var root = XElement.Parse(xml);
        vm.Editor.Write(root);
        sub.Header = root.ToString();
        Assert.Equal("head", root.Elements().First().Name.LocalName);
        var saved = new TimedTextImsc11().ToText(sub, "test");
        Assert.Contains("custom", TimedText10.GetRegionsFromHeader(saved));
    }

    [AvaloniaFact]
    public void AddingRegionRefreshesChoicesEvenIfSelectedRegionDoesNotChange()
    {
        var vm = new TimedTextImsc11PropertiesViewModel();
        vm.Initialize(new Subtitle());
        var editor = vm.Editor;
        var current = editor.Selected!;
        var extra = current with { Id = "extra" };
        editor.Preset = new SeImscRegionPreset("Demo", current.Id, [current, extra]);
        editor.ApplyPresetCommand.Execute(null);
        Assert.Equal(current, editor.Selected);
        Assert.Contains(extra.Id, editor.RegionIds);
        Assert.Contains(extra.Id, vm.DefaultRegions);

        editor.Selected = extra;
        editor.Update(extra with { Width = 0 });
        editor.Preset = new SeImscRegionPreset("Other", current.Id, [current]);
        editor.ApplyPresetCommand.Execute(null);
        Assert.Equal(extra.Id, editor.Selected?.Id);
        Assert.False(editor.Selected!.FitsFrame);
    }

    [AvaloniaFact]
    public void MovingCustomRegionKeepsCueAndUnrelatedAttributes()
    {
        const string xml = """
            <tt xmlns="http://www.w3.org/ns/ttml" xmlns:tts="http://www.w3.org/ns/ttml#styling">
              <head><layout>
                <region xml:id="custom" tts:origin="5% 5%" tts:extent="90% 15%" tts:padding="1%"/>
                <region xml:id="pixel" tts:origin="0px 0px" tts:extent="100px 100px"/>
              </layout></head>
              <body><div><p begin="00:00:01.000" end="00:00:02.000" region="custom">Hello</p></div></body>
            </tt>
            """;
        var format = new TimedTextImsc11();
        var sub = new Subtitle();
        format.LoadSubtitle(sub, xml.SplitToLines(), "sample.ttml");
        var line = new SubtitleLineViewModel(sub.Paragraphs.Single(), format);
        var vm = new TimedTextImsc11PropertiesViewModel();
        vm.Initialize(sub);
        var region = Assert.Single(vm.Editor.Regions);
        vm.Editor.Update(region with { Y = 70.125m, DisplayAlign = "after" });
        var header = XElement.Parse(sub.Header);
        vm.Editor.Write(header);
        sub.Header = header.ToString();
        sub.Paragraphs[0] = line.ToParagraph(format);
        var saved = XElement.Parse(format.ToText(sub, "test"));
        Assert.Equal("custom", saved.Descendants(saved.Name.Namespace + "p").Single().Attribute("region")?.Value);
        Assert.Contains("5% 70.125%", saved.ToString());
        Assert.Contains("tts:padding=\"1%\"", saved.ToString());
        Assert.Contains("100px 100px", saved.ToString());
    }
}
