using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Enums;
using Nikse.SubtitleEdit.Features.Main;

namespace UITests.Features.Main;

/// <summary>
/// Issue #14621: toggling dialog dashes must be idempotent — pressing the shortcut on a
/// paragraph that already has dashes must never stack "- - - ".
/// </summary>
public class ToggleDialogDashesTests
{
    private static DialogSplitMerge Helper() => new() { DialogStyle = DialogType.DashBothLinesWithSpace, SkipLineEndingCheck = true };

    [Fact]
    public void Add_OnPlainDialog_AddsDashes()
    {
        var result = MainViewModel.AddDialogDashes("Hello" + Environment.NewLine + "World", Helper());
        Assert.Equal("- Hello" + Environment.NewLine + "- World", result);
    }

    [Fact]
    public void Add_OnAlreadyDashed_DoesNotStack()
    {
        var input = "- Elle a des ecchymoses puis" + Environment.NewLine + "- une blessure à la tête.";
        var result = MainViewModel.AddDialogDashes(input, Helper());
        Assert.Equal(input, result);
    }

    [Fact]
    public void Add_OnStackedDashes_CollapsesToOne()
    {
        var input = "- - - - - Elle a des ecchymoses puis" + Environment.NewLine + "- - - - - une blessure à la tête.";
        var result = MainViewModel.AddDialogDashes(input, Helper());
        Assert.Equal("- Elle a des ecchymoses puis" + Environment.NewLine + "- une blessure à la tête.", result);
    }

    [Fact]
    public void Add_KeepsStartTags()
    {
        var result = MainViewModel.AddDialogDashes("<i>Hello</i>" + Environment.NewLine + "World", Helper());
        Assert.Equal("<i>- Hello</i>" + Environment.NewLine + "- World", result);
    }

    [Fact]
    public void Remove_StripsStackedDashes()
    {
        var input = "- - - Hello" + Environment.NewLine + "-World";
        var result = MainViewModel.RemoveDialogDashes(input);
        Assert.Equal("Hello" + Environment.NewLine + "World", result);
    }

    [Fact]
    public void Add_SingleLine_Unchanged()
    {
        Assert.Equal("Hello", MainViewModel.AddDialogDashes("Hello", Helper()));
    }

    // Issue #17551: toggling dashes must keep the caret on the same character.

    private static readonly string Nl = Environment.NewLine;

    [Fact]
    public void Caret_AtEnd_StaysAtEnd_WhenAdding()
    {
        var oldText = "Hello" + Nl + "World";
        var newText = MainViewModel.AddDialogDashes(oldText, Helper());
        Assert.Equal(newText.Length, MainViewModel.MapCaretAfterDialogDashToggle(oldText, newText, oldText.Length));
    }

    [Fact]
    public void Caret_AtEnd_StaysAtEnd_WhenRemoving()
    {
        var oldText = "- Hello" + Nl + "- World";
        var newText = MainViewModel.RemoveDialogDashes(oldText);
        Assert.Equal(newText.Length, MainViewModel.MapCaretAfterDialogDashToggle(oldText, newText, oldText.Length));
    }

    [Fact]
    public void Caret_MidSecondLine_StaysOnSameCharacter()
    {
        var oldText = "Hello" + Nl + "World";
        var caret = oldText.IndexOf("rld", StringComparison.Ordinal);
        var newText = MainViewModel.AddDialogDashes(oldText, Helper());
        var mapped = MainViewModel.MapCaretAfterDialogDashToggle(oldText, newText, caret);
        Assert.Equal("rld", newText.Substring(mapped));
    }

    [Fact]
    public void Caret_EndOfFirstLine_StaysAtEndOfFirstLine()
    {
        var oldText = "Hello" + Nl + "World";
        var newText = MainViewModel.AddDialogDashes(oldText, Helper());
        Assert.Equal("- Hello".Length, MainViewModel.MapCaretAfterDialogDashToggle(oldText, newText, "Hello".Length));
    }

    [Fact]
    public void Caret_AtLineStart_LandsBeforeText_WhenAdding()
    {
        var oldText = "Hello" + Nl + "World";
        var newText = MainViewModel.AddDialogDashes(oldText, Helper());
        var mapped = MainViewModel.MapCaretAfterDialogDashToggle(oldText, newText, 0);
        Assert.Equal(2, mapped); // "- |Hello"
    }

    [Fact]
    public void Caret_InsideDashPrefix_LandsAtLineStart_WhenRemoving()
    {
        var oldText = "- Hello" + Nl + "- World";
        var newText = MainViewModel.RemoveDialogDashes(oldText);
        var caret = ("- Hello" + Nl).Length + 1; // between "-" and " " on line 2
        var mapped = MainViewModel.MapCaretAfterDialogDashToggle(oldText, newText, caret);
        Assert.Equal(("Hello" + Nl).Length, mapped);
    }

    [Fact]
    public void Caret_RoundTrip_ReturnsToSamePosition()
    {
        var text = "Hello there" + Nl + "World";
        var caret = 3;
        var on = MainViewModel.AddDialogDashes(text, Helper());
        var caretOn = MainViewModel.MapCaretAfterDialogDashToggle(text, on, caret);
        var off = MainViewModel.RemoveDialogDashes(on);
        Assert.Equal(text, off);
        Assert.Equal(caret, MainViewModel.MapCaretAfterDialogDashToggle(on, off, caretOn));
    }
}
