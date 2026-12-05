using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Features.Shared;

/// <summary>
/// <see cref="MessageBox"/> lays its buttons out in the platform's order, like the other dialogs'
/// button bars: on macOS/Linux the dismissing buttons (Cancel, No) on the left and the positive
/// answer (Yes/OK) on the far right; on Windows the positive answer first (Yes, No, Cancel). The
/// default (primary, focused) button is the same on every platform and sits on the primary edge
/// (far left on Windows, far right on macOS/Linux).
/// </summary>
public class MessageBoxButtonOrderTests
{
    [Theory]
    [InlineData(MessageBoxButtons.OK, "OK*")]
    [InlineData(MessageBoxButtons.OKCancel, "Cancel OK*")]
    [InlineData(MessageBoxButtons.YesNo, "No Yes*")]
    [InlineData(MessageBoxButtons.YesNoCancel, "Cancel No Yes*")]
    [InlineData(MessageBoxButtons.Cancel, "Cancel*")]
    public void PrimaryLast_DismissLeft_PositiveRightAndDefault(MessageBoxButtons buttons, string expected)
    {
        Assert.Equal(expected, Describe(MessageBox.GetButtonLayout(buttons, primaryFirst: false)));
    }

    [Theory]
    [InlineData(MessageBoxButtons.OK, "OK*")]
    [InlineData(MessageBoxButtons.OKCancel, "OK* Cancel")]
    [InlineData(MessageBoxButtons.YesNo, "Yes* No")]
    [InlineData(MessageBoxButtons.YesNoCancel, "Yes* No Cancel")]
    [InlineData(MessageBoxButtons.Cancel, "Cancel*")]
    public void PrimaryFirst_PositiveLeftAndDefault_DismissRight(MessageBoxButtons buttons, string expected)
    {
        Assert.Equal(expected, Describe(MessageBox.GetButtonLayout(buttons, primaryFirst: true)));
    }

    [Theory]
    [InlineData(false, "Cancel Custom2 Custom3 Custom1*")]
    [InlineData(true, "Custom1* Custom2 Custom3 Cancel")]
    public void CustomChoicesWithCancel_FirstIsDefault_OnThePrimaryEdge(bool primaryFirst, string expected)
    {
        var layout = MessageBox.GetButtonLayout(MessageBoxButtons.Cancel, "CUDA", "Vulkan", "CPU", primaryFirst: primaryFirst);
        Assert.Equal(expected, Describe(layout));
    }

    [Theory]
    [InlineData(false, "No Yes Custom1*")]
    [InlineData(true, "Custom1* Yes No")]
    public void CustomChoiceWithYesNo_IsDefault_OnThePrimaryEdge(bool primaryFirst, string expected)
    {
        var layout = MessageBox.GetButtonLayout(MessageBoxButtons.YesNo, "Yes, never ask again", primaryFirst: primaryFirst);
        Assert.Equal(expected, Describe(layout));
    }

    [Theory]
    [InlineData(false, "OK Custom1*")]
    [InlineData(true, "Custom1* OK")]
    public void CustomChoiceWithOk_IsDefault_OnThePrimaryEdge(bool primaryFirst, string expected)
    {
        var layout = MessageBox.GetButtonLayout(MessageBoxButtons.OK, "Import plain text", primaryFirst: primaryFirst);
        Assert.Equal(expected, Describe(layout));
    }

    [Theory]
    [InlineData(false, "Cancel Custom1 Custom2 Custom3*")]
    [InlineData(true, "Custom3* Custom1 Custom2 Cancel")]
    public void PreferredDefault_MovesToThePrimaryEdge_OthersKeepTheirOrder(bool primaryFirst, string expected)
    {
        var layout = MessageBox.GetButtonLayout(MessageBoxButtons.Cancel, "CPU", "Vulkan", "CUDA", preferredDefault: MessageBoxResult.Custom3, primaryFirst: primaryFirst);
        Assert.Equal(expected, Describe(layout));
    }

    [Theory]
    [InlineData(false, "Cancel* No Yes")]
    [InlineData(true, "Yes No Cancel*")]
    public void DismissingPreferredDefault_StaysInPlace(bool primaryFirst, string expected)
    {
        var layout = MessageBox.GetButtonLayout(MessageBoxButtons.YesNoCancel, preferredDefault: MessageBoxResult.Cancel, primaryFirst: primaryFirst);
        Assert.Equal(expected, Describe(layout));
    }

    [Fact]
    public void PlatformConvention_PrimaryFirstOnlyOnWindows()
    {
        Assert.Equal(OperatingSystem.IsWindows(), EditorChrome.IsPrimaryButtonFirst);
    }

    [Fact]
    public void ButtonBarOrder_ReversedOnlyWhenPrimaryFirst()
    {
        var given = new[] { "Cancel", "Retry", "OK" };
        Assert.Equal(given, EditorChrome.InPlatformButtonOrder(given, primaryFirst: false));
        Assert.Equal(new[] { "OK", "Retry", "Cancel" }, EditorChrome.InPlatformButtonOrder(given, primaryFirst: true));
        Assert.Equal(new[] { "Cancel", "Retry", "OK" }, given); // the input is not changed
    }

    [AvaloniaFact]
    public void HandBuiltButtonRow_ReorderedOnlyWhenPrimaryFirst()
    {
        Control[] Row() => new Control[] { new Button { Name = "Cancel" }, new Button { Name = "Apply" }, new Button { Name = "OK" } };
        string Names(Panel p) => string.Join(" ", p.Children.Select(c => c.Name));

        var asGiven = new StackPanel();
        asGiven.Children.AddRange(Row());
        Assert.Equal("Cancel Apply OK", Names(EditorChrome.WithPlatformButtonOrder(asGiven, primaryFirst: false)));

        var reversed = new StackPanel();
        reversed.Children.AddRange(Row());
        Assert.Equal("OK Apply Cancel", Names(EditorChrome.WithPlatformButtonOrder(reversed, primaryFirst: true)));
    }

    [AvaloniaFact]
    public void ButtonGroup_ActionsStayFirst_CancelOkInPlatformOrder()
    {
        Control[] Actions() => new Control[] { new Button { Name = "Back" }, new Button { Name = "Skip" } };
        Control[] Pair() => new Control[] { new Button { Name = "Cancel" }, new Button { Name = "OK" } };
        string Names(Panel p) => string.Join(" ", p.Children.Select(c => c.Name));

        Assert.Equal("Back Skip Cancel OK", Names(EditorChrome.MakeButtonGroup(Actions(), Pair(), primaryFirst: false)));
        Assert.Equal("Back Skip OK Cancel", Names(EditorChrome.MakeButtonGroup(Actions(), Pair(), primaryFirst: true)));
    }

    [AvaloniaFact]
    public void ButtonGroup_IsOneBarItem_SoTheBarCannotMoveActionsPastCancel()
    {
        var group = EditorChrome.MakeButtonGroup([new Button { Name = "Back" }], new Button { Name = "Cancel" }, new Button { Name = "Done" });
        var bar = EditorChrome.MakeButtonBar(null, group);

        var names = bar.GetLogicalDescendants().OfType<Button>().Select(b => b.Name).ToList();
        Assert.Equal(EditorChrome.IsPrimaryButtonFirst ? new[] { "Back", "Done", "Cancel" } : new[] { "Back", "Cancel", "Done" }, names);
    }

    [AvaloniaFact]
    public void DownloadDialogs_RetryOnThePrimarySide()
    {
        var cancel = new Button { Name = "Cancel" };
        var retry = new Button { Name = "Retry" };
        var bar = DownloadWindowUi.MakeButtonBar(cancel, retry);

        var names = bar.GetLogicalDescendants().OfType<Button>().Select(b => b.Name).ToList();
        Assert.Equal(EditorChrome.IsPrimaryButtonFirst ? new[] { "Retry", "Cancel" } : new[] { "Cancel", "Retry" }, names);
    }

    private static string Describe(IReadOnlyList<(MessageBoxResult Result, bool IsDefault)> layout) =>
        string.Join(" ", layout.Select(b => b.Result + (b.IsDefault ? "*" : string.Empty)));
}
