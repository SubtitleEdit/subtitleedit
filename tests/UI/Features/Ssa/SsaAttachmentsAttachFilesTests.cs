using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Ssa;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Ssa;

/// <summary>
/// Attaching files (picker and drag and drop share AttachFiles) - same rules as the ASSA window.
/// </summary>
public class SsaAttachmentsAttachFilesTests
{
    [AvaloniaFact]
    public void AttachFiles_AddsFontsAndImages_SkipsOthersMissingAndDuplicates()
    {
        var folder = Path.Combine(Path.GetTempPath(), "se-attach-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var font = Path.Combine(folder, "a.ttf");
            var image = Path.Combine(folder, "b.png");
            var other = Path.Combine(folder, "c.txt");
            File.WriteAllBytes(font, new byte[100]);
            File.WriteAllBytes(image, new byte[50]);
            File.WriteAllText(other, "x");

            var vm = new SsaAttachmentsViewModel(new FileHelper());
            vm.AttachFiles([font, image, other, Path.Combine(folder, "missing.ttf"), font]);

            Assert.Equal(2, vm.Attachments.Count);
            Assert.Equal(Se.Language.General.Fonts, vm.Attachments[0].Category);
            Assert.Equal(Se.Language.Assa.Graphics, vm.Attachments[1].Category);
            Assert.Same(vm.Attachments[1], vm.SelectedAttachment);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
