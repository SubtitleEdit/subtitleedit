using System.Text;
using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Tools.SplitSubtitle;

namespace UITests.Features.Tools.SplitSubtitle;

public class SplitSubtitleSaveTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();

    public void Dispose() => _folder.Delete(true);

    [AvaloniaFact]
    public async Task ChangeFormatBeforeSaving_WritesBothPartsAsReadableStl()
    {
        using var settings = new SettingsScope("General.CurrentFrameRate");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var helper = Ebu.EbuUiHelper;
        var vm = new SplitSubtitleViewModel(null!, null!);
        try
        {
            Ebu.EbuUiHelper = null;
            var source = new Subtitle();
            source.Paragraphs.Add(new Paragraph("First", 1000, 2000));
            source.Paragraphs.Add(new Paragraph("Second", 3000, 4000));
            vm.Initialize(Path.Combine(_folder.FullName, "movie.srt"), source);
            vm.SelectedSubtitleFormat = new SubRip();
            vm.UpdateSplit();
            vm.NumberOfEqualParts = 2;
            vm.SelectedSubtitleFormat = new Ebu();
            var parts = vm.UpdateSplit();
            Assert.Equal(2, parts.Count);
            for (var i = 0; i < parts.Count; i++)
            {
                Assert.Equal($"movie.Part{i + 1}.stl", vm.SplitItems[i].FileName);
                var path = Path.Combine(vm.OutputFolder, vm.SplitItems[i].FileName);
                Assert.True(await vm.SavePartAsync(path, parts[i], vm.SelectedSubtitleFormat, vm.SelectedEncoding!));
                var reloaded = new Subtitle();
                var reader = new Ebu();
                Assert.True(reader.IsMine(null, path));
                reader.LoadSubtitle(reloaded, null, path);
                Assert.Equal(source.Paragraphs[i].Text, Assert.Single(reloaded.Paragraphs).Text);
            }
        }
        finally
        {
            vm.OnClosingCleanup();
            Ebu.EbuUiHelper = helper;
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TextParts_RespectUtf8BomChoice(bool bom)
    {
        var vm = new SplitSubtitleViewModel(null!, null!);
        try
        {
            var part = new Subtitle();
            part.Paragraphs.Add(new Paragraph("Høj", 1000, 2000));
            var selected = vm.Encodings.Single(e => e.DisplayName == (bom ? TextEncoding.Utf8WithBom : TextEncoding.Utf8WithoutBom));
            var path = Path.Combine(_folder.FullName, "movie.Part1.srt");
            Assert.True(await vm.SavePartAsync(path, part, new SubRip(), selected));
            Assert.Equal(bom, FileUtil.HasUtf8Bom(path));
            Assert.Contains("Høj", File.ReadAllText(path));
        }
        finally
        {
            vm.OnClosingCleanup();
        }
    }
}
