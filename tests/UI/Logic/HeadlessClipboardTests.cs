using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

public class HeadlessClipboardTests
{
    [AvaloniaFact]
    public async Task CopyImageUsesHeadlessClipboard()
    {
        Assert.True(ClipboardHelper.UseAvaloniaClipboardOnly);
        var window = new Window();
        try
        {
            window.Show();
            var clipboard = window.Clipboard!;
            using var image = new RenderTargetBitmap(new PixelSize(3, 5));
            await ClipboardHelper.CopyImageToClipboard(clipboard, image);
            var result = await clipboard.TryGetBitmapAsync();
            Assert.Equal(image.PixelSize, result?.PixelSize);
            await clipboard.ClearAsync();
        }
        finally
        {
            window.Close();
        }
    }
}
