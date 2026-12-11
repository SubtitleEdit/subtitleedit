using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Options.Shortcuts;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic;

public class ShortcutsLinuxDefaultsTests
{
    [Theory]
    [InlineData(nameof(MainViewModel.CommandShowSettingsCommand), ",")]
    [InlineData(nameof(MainViewModel.CommandShowSettingsShortcutsCommand), "?")]
    [InlineData(nameof(MainViewModel.CommandExitCommand), "W")]
    [InlineData(nameof(MainViewModel.CommandQuitApplicationCommand), "Q")]
    public void DesktopDefaultsAreLinuxOnly(string action, string key)
    {
        Assert.Equal(["Ctrl", key], GetLinuxDefaults().Single(s => s.ActionName == action).Keys);
        Assert.DoesNotContain(ShortcutsMain.GetDefaultShortcuts(null!, isMacOS: false), s => s.ActionName == action);
        Assert.DoesNotContain(ShortcutsMain.GetDefaultShortcuts(null!, isMacOS: true), s => s.ActionName == action);
    }

    [Fact]
    public void UpgradeRespectsExistingBindingsAndDeliberatelyClearedKeys()
    {
        var settings = new Se();
        var userShortcut = new SeShortCut(nameof(MainViewModel.FocusSelectedLineCommand), ["W", "Control"]);
        var cleared = new SeShortCut(nameof(MainViewModel.CommandShowSettingsCommand), []);
        settings.Shortcuts.AddRange([userShortcut, cleared]);

        var defaults = GetLinuxDefaults();
        settings.AddMissingShortcutDefaults(defaults);
        settings.AddMissingShortcutDefaults(defaults);

        Assert.Same(userShortcut, settings.Shortcuts.Single(s => s.ActionName == userShortcut.ActionName));
        Assert.Empty(settings.Shortcuts.Single(s => s.ActionName == cleared.ActionName).Keys);
        Assert.DoesNotContain(settings.Shortcuts, s => s.ActionName == nameof(MainViewModel.CommandExitCommand));
        Assert.Equal(["Ctrl", "Q"], settings.Shortcuts.Single(s => s.ActionName == nameof(MainViewModel.CommandQuitApplicationCommand)).Keys);
    }

    [Theory]
    [InlineData(Key.OemQuestion, PhysicalKey.Slash, KeyModifiers.Control | KeyModifiers.Shift, "?", true)]
    [InlineData(Key.OemQuestion, PhysicalKey.Minus, KeyModifiers.Control | KeyModifiers.Shift, "?", true)]
    [InlineData(Key.OemQuestion, PhysicalKey.Slash, KeyModifiers.Control, "/", false)]
    [InlineData(Key.OemQuestion, PhysicalKey.Slash, KeyModifiers.Shift, "?", false)]
    [InlineData(Key.OemQuestion, PhysicalKey.Slash, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift, "?", false)]
    [InlineData(Key.OemComma, PhysicalKey.Comma, KeyModifiers.Control, ",", true)]
    [InlineData(Key.OemComma, PhysicalKey.M, KeyModifiers.Control, ",", true)]
    [InlineData(Key.OemSemicolon, PhysicalKey.Comma, KeyModifiers.Control, ";", false)]
    public void DesktopPunctuationMatchesTheLayoutSymbol(Key key, PhysicalKey physicalKey, KeyModifiers modifiers, string symbol, bool matches)
    {
        var manager = new ShortcutManager();
        var command = new RelayCommand(() => { });
        var action = symbol is "?" or "/" ? nameof(MainViewModel.CommandShowSettingsShortcutsCommand) : nameof(MainViewModel.CommandShowSettingsCommand);
        manager.RegisterShortcut(new ShortCut(action, GetLinuxDefaults().Single(s => s.ActionName == action).Keys, ShortcutCategory.General, command));

        var e = new KeyEventArgs { Key = key, PhysicalKey = physicalKey, KeyModifiers = modifiers, KeySymbol = symbol };
        manager.OnKeyPressed(null, e);

        Assert.Same(matches ? command : null, manager.CheckShortcuts(e, nameof(ShortcutCategory.General)));
    }

    [Fact]
    public void PhysicalUserBindingWinsOverSymbolDefault()
    {
        var manager = new ShortcutManager();
        var custom = new RelayCommand(() => { });
        manager.RegisterShortcut(new ShortCut("Shortcuts", ["Ctrl", "?"], ShortcutCategory.General, new RelayCommand(() => { })));
        manager.RegisterShortcut(new ShortCut("Custom", ["Ctrl", "Shift", "Minus"], ShortcutCategory.General, custom));

        var e = new KeyEventArgs
        {
            Key = Key.OemQuestion,
            PhysicalKey = PhysicalKey.Minus,
            KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift,
            KeySymbol = "?",
        };
        manager.OnKeyPressed(null, e);

        Assert.Same(custom, manager.CheckShortcuts(e, nameof(ShortcutCategory.General)));
    }

    private static List<SeShortCut> GetLinuxDefaults() =>
        ShortcutsMain.GetDefaultShortcuts(null!, isMacOS: false, isLinux: true);
}
