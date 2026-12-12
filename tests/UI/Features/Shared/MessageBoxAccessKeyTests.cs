using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Shared;

namespace UITests.Features.Shared;

/// <summary>
/// Message box buttons answer to their access letter, with or without Alt, like classic Win32
/// message boxes (#17601): Y = Yes, N = No, A = Cancel ("C_ancel"), O = OK.
/// </summary>
public class MessageBoxAccessKeyTests
{
    [AvaloniaTheory]
    [InlineData(MessageBoxButtons.YesNoCancel, PhysicalKey.Y, MessageBoxResult.Yes)]
    [InlineData(MessageBoxButtons.YesNoCancel, PhysicalKey.N, MessageBoxResult.No)]
    [InlineData(MessageBoxButtons.YesNoCancel, PhysicalKey.A, MessageBoxResult.Cancel)]
    [InlineData(MessageBoxButtons.OKCancel, PhysicalKey.O, MessageBoxResult.OK)]
    public void BareAccessLetter_ClicksMatchingButton(MessageBoxButtons buttons, PhysicalKey key, MessageBoxResult expected)
    {
        var (owner, box, result) = Open(buttons);
        try
        {
            Tap(box, key, RawInputModifiers.None);

            Assert.True(result.IsCompleted);
            Assert.Equal(expected, result.Result);
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public void AltAccessLetter_ClicksMatchingButton()
    {
        var (owner, box, result) = Open(MessageBoxButtons.YesNo);
        try
        {
            // The Alt+letter HotKey clicks on KeyDown, closing the dialog before any release.
            box.KeyPressQwerty(PhysicalKey.N, RawInputModifiers.Alt);
            Dispatcher.UIThread.RunJobs();

            Assert.True(result.IsCompleted);
            Assert.Equal(MessageBoxResult.No, result.Result);
        }
        finally
        {
            owner.Close();
        }
    }

    [AvaloniaFact]
    public void LetterWithoutButton_DoesNothing()
    {
        var (owner, box, result) = Open(MessageBoxButtons.YesNo);
        try
        {
            Tap(box, PhysicalKey.Q, RawInputModifiers.None);

            Assert.False(result.IsCompleted);
        }
        finally
        {
            box.Close();
            owner.Close();
        }
    }

    [AvaloniaFact]
    public void LetterPressedRightAfterOpening_IsIgnored()
    {
        // A letter shortcut that opened the dialog may still be down: the startup guard drops it.
        var owner = new Window();
        owner.Show();
        var box = new MessageBox("Title", "Message", MessageBoxButtons.YesNo, MessageBoxIcon.None);
        var result = box.ShowDialog<MessageBoxResult>(owner);
        Dispatcher.UIThread.RunJobs();
        try
        {
            box.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(60);
            box.KeyReleaseQwerty(PhysicalKey.Y, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();

            Assert.False(result.IsCompleted);
        }
        finally
        {
            box.Close();
            owner.Close();
        }
    }

    private static (Window Owner, MessageBox Box, Task<MessageBoxResult> Result) Open(MessageBoxButtons buttons)
    {
        var owner = new Window();
        owner.Show();
        var box = new MessageBox("Title", "Message", buttons, MessageBoxIcon.None);
        var result = box.ShowDialog<MessageBoxResult>(owner);
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(250); // past the 200 ms startup guard
        return (owner, box, result);
    }

    private static void Tap(Window window, PhysicalKey key, RawInputModifiers modifiers)
    {
        window.KeyPressQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(60); // a real tap, not an auto-repeat release
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }
}
