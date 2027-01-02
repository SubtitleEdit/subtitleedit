using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Plugins;

namespace UITests.Features.Main;

/// <summary>
/// A binary format such as EBU STL has no text form (Ebu.ToText returns "Not supported!"), so
/// plugins could only see - and return - SubRip, which drops the GSI header and the teletext rows.
/// The request now carries the header and the paragraphs, and a response with paragraphs is
/// applied without a re-parse.
/// </summary>
public class PluginParagraphsTests : IDisposable
{
    private static readonly string GsiHeader = new Ebu.EbuGeneralSubtitleInformation().ToString();

    // Selecting EBU STL forces frame mode through the session-only override (and flips libse's
    // time format); left behind, every later test that parses or compares times runs in frames.
    private readonly SettingsScope _settings = new("General.UseFrameMode");

    public void Dispose()
    {
        _settings.Dispose();
    }

    [AvaloniaFact]
    public void BuildPluginRequest_BinaryFormat_SendsHeaderAndParagraphs()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f is Ebu);
            GetWorkingSubtitle(vm).Header = GsiHeader;
            AddLine(vm, "Hallo", 36_000_000, 36_002_000, "22");

            var request = (PluginRequest)typeof(MainViewModel)
                .GetMethod("BuildPluginRequest", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(vm, new object[] { CreatePlugin(), new List<int>() })!;

            Assert.Equal(string.Empty, request.Subtitle.Native);
            Assert.Equal(GsiHeader, request.Subtitle.Header);
            var paragraph = Assert.Single(request.Subtitle.Paragraphs!);
            Assert.Equal("Hallo", paragraph.Text);
            Assert.Equal("22", paragraph.MarginV);
            Assert.Equal(36_000_000, paragraph.StartMs);
            Assert.NotNull(request.Rules);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void BuildPluginRequest_NoOriginal_OmitsOriginalSubtitle()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            AddLine(vm, "Hello", 1_000, 3_000, string.Empty);

            var request = InvokeBuildPluginRequest(vm);

            Assert.Null(request.OriginalSubtitle);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void BuildPluginRequest_WithOriginal_SendsOriginalSubtitle()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f is SubRip);
            AddLine(vm, "Hej verden", 1_000, 3_000, string.Empty);
            AddLine(vm, "Farvel", 4_000, 6_000, string.Empty);
            vm.Subtitles[0].OriginalText = "Hello world";
            vm.Subtitles[1].OriginalText = "Goodbye";
            vm.ShowColumnOriginalText = true;

            var request = InvokeBuildPluginRequest(vm);

            Assert.NotNull(request.OriginalSubtitle);
            Assert.Equal(new[] { "Hej verden", "Farvel" }, request.Subtitle.Paragraphs!.Select(p => p.Text));
            Assert.Equal(new[] { "Hello world", "Goodbye" }, request.OriginalSubtitle!.Paragraphs!.Select(p => p.Text));
            Assert.Contains("Goodbye", request.OriginalSubtitle.SubRip);
            Assert.Equal(new SubRip().Name, request.OriginalSubtitle.Format);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    private static PluginRequest InvokeBuildPluginRequest(MainViewModel vm)
    {
        return (PluginRequest)typeof(MainViewModel)
            .GetMethod("BuildPluginRequest", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(vm, new object[] { CreatePlugin(), new List<int>() })!;
    }

    [AvaloniaFact]
    public async Task ApplyPluginSubtitle_Paragraphs_KeepRowsAndReplaceHeader()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f is Ebu);
            GetWorkingSubtitle(vm).Header = GsiHeader;
            AddLine(vm, "Hallo", 36_000_000, 36_002_000, "23");

            var newHeader = "850" + GsiHeader.Substring(3);
            var response = new PluginResponse
            {
                Status = PluginConstants.StatusOk,
                Subtitle = new PluginSubtitle
                {
                    Header = newHeader,
                    Paragraphs = new List<PluginParagraph>
                    {
                        new() { StartMs = 36_000_000, EndMs = 36_000_200, Text = string.Empty, MarginV = "22" },
                        new() { StartMs = 36_001_000, EndMs = 36_003_000, Text = "Hallo", MarginV = "22" },
                    },
                },
            };

            var applied = await (Task<bool>)typeof(MainViewModel)
                .GetMethod("ApplyPluginSubtitle", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(vm, new object[] { CreatePlugin(), response })!;

            Assert.True(applied);
            Assert.IsType<Ebu>(vm.SelectedSubtitleFormat);
            Assert.Equal(new[] { string.Empty, "Hallo" }, vm.Subtitles.Select(p => p.Text));
            Assert.Equal(new[] { "22", "22" }, vm.Subtitles.Select(p => p.MarginV));
            Assert.Equal(newHeader, vm.GetUpdateSubtitle().Header);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [Fact]
    public void PluginParagraph_BookmarkColor_RoundTrips()
    {
        var paragraph = new Paragraph("Hello", 1_000, 3_000) { Bookmark = "Check", BookmarkColor = 2 };

        var pluginParagraph = PluginRequestHelper.ToPluginParagraph(paragraph);
        var back = PluginRequestHelper.FromPluginParagraph(pluginParagraph);

        Assert.Equal(2, pluginParagraph.BookmarkColor);
        Assert.Equal("Check", back.Bookmark);
        Assert.Equal(2, back.BookmarkColor);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(7, 5)]
    public void FromPluginParagraph_BookmarkColorOutOfRange_IsClamped(int color, int expected)
    {
        var back = PluginRequestHelper.FromPluginParagraph(new PluginParagraph { Text = "x", Bookmark = "Check", BookmarkColor = color });

        Assert.Equal(expected, back.BookmarkColor);
    }

    [Fact]
    public void FromPluginParagraph_BookmarkColorWithoutBookmark_IsIgnored()
    {
        var back = PluginRequestHelper.FromPluginParagraph(new PluginParagraph { Text = "x", BookmarkColor = 2 });

        Assert.Null(back.Bookmark);
        Assert.Equal(0, back.BookmarkColor);
    }

    [Fact]
    public void PluginParagraph_BookmarkColor_ReadFromJsonAndDefaultsToZero()
    {
        var json = "[{\"text\":\"a\",\"bookmark\":\"Missing line here\",\"bookmarkColor\":2},{\"text\":\"b\",\"bookmark\":\"Mine\"}]";

        var paragraphs = System.Text.Json.JsonSerializer.Deserialize<List<PluginParagraph>>(json, PluginJsonContext.Default.Options)!;

        Assert.Equal(new[] { 2, 0 }, paragraphs.Select(p => p.BookmarkColor));
    }

    [AvaloniaFact]
    public async Task ApplyPluginSubtitle_ParagraphsKeepAndSetBookmarkColors()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f is SubRip);
            AddLine(vm, "One", 1_000, 2_000, string.Empty);
            AddLine(vm, "Two", 3_000, 4_000, string.Empty);
            vm.Subtitles[0].Bookmark = "User bookmark";
            vm.Subtitles[0].BookmarkColor = 1;

            // A plugin echoes the user's bookmark back and only changes the second line's colour.
            var pluginParagraphs = vm.GetUpdateSubtitle().Paragraphs.Select(PluginRequestHelper.ToPluginParagraph).ToList();
            pluginParagraphs[1].Bookmark = "Missing line here";
            pluginParagraphs[1].BookmarkColor = 2;
            var response = new PluginResponse
            {
                Status = PluginConstants.StatusOk,
                Subtitle = new PluginSubtitle { Paragraphs = pluginParagraphs },
            };

            var applied = await (Task<bool>)typeof(MainViewModel)
                .GetMethod("ApplyPluginSubtitle", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(vm, new object[] { CreatePlugin(), response })!;

            Assert.True(applied);
            Assert.Equal(new[] { "User bookmark", "Missing line here" }, vm.Subtitles.Select(p => p.Bookmark));
            Assert.Equal(new[] { 1, 2 }, vm.Subtitles.Select(p => p.BookmarkColor));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    private static InstalledPlugin CreatePlugin() => new()
    {
        Manifest = new PluginManifest { Name = "Test plugin" },
        FolderPath = string.Empty,
        ManifestPath = string.Empty,
    };

    private static Subtitle GetWorkingSubtitle(MainViewModel vm)
    {
        return (Subtitle)typeof(MainViewModel)
            .GetField("_subtitle", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(vm)!;
    }

    private static (Window Window, MainViewModel Vm) CreateMainViewModel()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var window = new Window { Width = 1200, Height = 800 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        return (window, (MainViewModel)view.DataContext!);
    }

    private static void AddLine(MainViewModel vm, string text, int startMs, int endMs, string marginV)
    {
        vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph(text, startMs, endMs) { Margin = new Margin(vertical: marginV) }, null!)
        {
            Number = vm.Subtitles.Count + 1,
        });
    }

    private static void CloseWindow(Window window, MainViewModel vm)
    {
        Dispatcher.UIThread.RunJobs();
        foreach (var ownedWindow in window.OwnedWindows.ToArray())
        {
            ownedWindow.Close();
        }

        window.Closing -= vm.OnClosing;
        if (window.IsVisible)
        {
            window.Close();
        }
    }
}
