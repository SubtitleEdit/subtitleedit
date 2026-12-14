using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Options.Shortcuts;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

public class ShortcutManagerTests
{
    private static KeyEventArgs KeyEvent(Key key, PhysicalKey physicalKey, KeyModifiers modifiers)
    {
        return new KeyEventArgs
        {
            Key = key,
            PhysicalKey = physicalKey,
            KeyModifiers = modifiers,
        };
    }

    [Theory]
    [InlineData(Key.Home, PhysicalKey.NumPad7, Key.NumPad7)]
    [InlineData(Key.Left, PhysicalKey.NumPad4, Key.NumPad4)]
    [InlineData(Key.Right, PhysicalKey.NumPad6, Key.NumPad6)]
    [InlineData(Key.End, PhysicalKey.NumPad1, Key.NumPad1)]
    [InlineData(Key.Home, PhysicalKey.Home, Key.Home)]
    public void GetShortcutKeyUsesPhysicalKeyForNumpad(Key key, PhysicalKey physicalKey, Key expected)
    {
        var result = ShortcutManager.GetShortcutKey(key, physicalKey);

        Assert.Equal(expected, result);
    }

    // GetShortcutKeyName must produce *distinct* tokens for the same physical
    // numpad key across NumLock states, and for numpad keys vs. their
    // main-keyboard counterparts. This is what lets users bind numpad-Delete
    // (NumLock off) independently from main Delete and from numpad-Decimal
    // (NumLock on) — the bug behind #10934.
    [Theory]
    // NumLock-off keys on the numpad
    [InlineData(Key.Delete, PhysicalKey.NumPadDecimal, "NumPadDelete")]
    [InlineData(Key.Insert, PhysicalKey.NumPad0, "NumPadInsert")]
    [InlineData(Key.End, PhysicalKey.NumPad1, "NumPadEnd")]
    [InlineData(Key.Down, PhysicalKey.NumPad2, "NumPadDown")]
    [InlineData(Key.PageDown, PhysicalKey.NumPad3, "NumPadPageDown")]
    [InlineData(Key.Left, PhysicalKey.NumPad4, "NumPadLeft")]
    [InlineData(Key.Right, PhysicalKey.NumPad6, "NumPadRight")]
    [InlineData(Key.Home, PhysicalKey.NumPad7, "NumPadHome")]
    [InlineData(Key.Up, PhysicalKey.NumPad8, "NumPadUp")]
    [InlineData(Key.PageUp, PhysicalKey.NumPad9, "NumPadPageUp")]
    // NumLock-on numpad keys (Key.ToString() already starts with "NumPad")
    [InlineData(Key.NumPad0, PhysicalKey.NumPad0, "NumPad0")]
    [InlineData(Key.NumPad5, PhysicalKey.NumPad5, "NumPad5")]
    [InlineData(Key.NumPad9, PhysicalKey.NumPad9, "NumPad9")]
    // macOS reports the centre numpad key as Key.Clear (#11655); the dispatch
    // token stays "NumPadClear" - CheckShortcuts maps it onto "NumPad5" at
    // the collapse stage so dropdown/NumLock-on "NumPad5" bindings fire.
    [InlineData(Key.Clear, PhysicalKey.NumPad5, "NumPadClear")]
    [InlineData(Key.Decimal, PhysicalKey.NumPadDecimal, "NumPadDecimal")]
    // Numpad arithmetic operators (+ - * /) intentionally keep their bare Key names:
    // they're unaffected by NumLock and have no main-keyboard equivalent, and prefixing
    // them would break matching against the Avalonia Key names used by default shortcuts
    // (e.g. Shift+Add waveform zoom). See ShortcutManager.GetShortcutKeyName.
    [InlineData(Key.Add, PhysicalKey.NumPadAdd, "Add")]
    [InlineData(Key.Subtract, PhysicalKey.NumPadSubtract, "Subtract")]
    [InlineData(Key.Divide, PhysicalKey.NumPadDivide, "Divide")]
    [InlineData(Key.Multiply, PhysicalKey.NumPadMultiply, "Multiply")]
    // Main-keyboard keys keep their plain names
    [InlineData(Key.Delete, PhysicalKey.Delete, "Delete")]
    [InlineData(Key.Home, PhysicalKey.Home, "Home")]
    [InlineData(Key.A, PhysicalKey.A, "A")]
    [InlineData(Key.F1, PhysicalKey.F1, "F1")]
    public void GetShortcutKeyNameDifferentiatesNumpad(Key key, PhysicalKey physicalKey, string expected)
    {
        var result = ShortcutManager.GetShortcutKeyName(key, physicalKey);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetShortcutKeyNameNumPadDeleteIsNotMainDelete()
    {
        // Same Avalonia Key value (Delete) but different physical keys must
        // produce different tokens so they can be bound independently.
        var numpad = ShortcutManager.GetShortcutKeyName(Key.Delete, PhysicalKey.NumPadDecimal);
        var main = ShortcutManager.GetShortcutKeyName(Key.Delete, PhysicalKey.Delete);

        Assert.NotEqual(numpad, main);
    }

    // Bug #11082: on a non-US layout (e.g. Swedish) Avalonia's Key enum is
    // derived from the produced character mapped against a US-keyboard table,
    // so Shift+. ('=>:') reports Key.OemSemicolon and Shift+, ('=>;') also
    // reports Key.OemSemicolon. Falling back to PhysicalKey for any Oem* key
    // gives each physical key a unique, layout-independent token.
    [Theory]
    [InlineData(Key.OemPeriod, PhysicalKey.Period, "Period")]
    [InlineData(Key.OemComma, PhysicalKey.Comma, "Comma")]
    [InlineData(Key.OemSemicolon, PhysicalKey.Period, "Period")]      // Swedish Shift+.
    [InlineData(Key.OemSemicolon, PhysicalKey.Comma, "Comma")]        // Swedish Shift+,
    [InlineData(Key.OemComma, PhysicalKey.IntlBackslash, "IntlBackslash")] // Swedish '<' next to Z
    [InlineData(Key.OemMinus, PhysicalKey.Minus, "Minus")]
    [InlineData(Key.OemPlus, PhysicalKey.Equal, "Equal")]
    [InlineData(Key.OemQuestion, PhysicalKey.Slash, "Slash")]
    [InlineData(Key.OemTilde, PhysicalKey.Backquote, "Backquote")]
    public void GetShortcutKeyNameUsesPhysicalKeyForOemKeys(Key key, PhysicalKey physicalKey, string expected)
    {
        var result = ShortcutManager.GetShortcutKeyName(key, physicalKey);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetShortcutKeyNameSwedishShiftPeriodNotEqualSwedishShiftComma()
    {
        // The collision behind #11082: both produce Key.OemSemicolon on Swedish,
        // so before the fix they shared a token and second-bound shortcut won.
        var shiftPeriod = ShortcutManager.GetShortcutKeyName(Key.OemSemicolon, PhysicalKey.Period);
        var shiftComma = ShortcutManager.GetShortcutKeyName(Key.OemSemicolon, PhysicalKey.Comma);

        Assert.NotEqual(shiftPeriod, shiftComma);
    }

    [Fact]
    public void MigrateLegacyOemKeysRewritesKnownTokensInPlace()
    {
        var keys = new List<string> { "Shift", "OemPeriod", "OemComma", "Oem1", "A" };

        ShortcutManager.MigrateLegacyOemKeys(keys);

        Assert.Equal(new[] { "Shift", "Period", "Comma", "Semicolon", "A" }, keys);
    }

    [Fact]
    public void MigrateLegacyOemKeysLeavesUnknownTokensUnchanged()
    {
        var keys = new List<string> { "Control", "F5", "NumPad7", "Period" };

        ShortcutManager.MigrateLegacyOemKeys(keys);

        Assert.Equal(new[] { "Control", "F5", "NumPad7", "Period" }, keys);
    }

    [Fact]
    public void BareDecimalBindingFiresFromNumpadDecimal()
    {
        // #15317: "Alt+Decimal" (from the key dropdown / SE 4 import) never matched the
        // "NumPadDecimal" token dispatched for the numpad '.' key.
        var manager = new ShortcutManager();
        var category = ShortcutCategory.SubtitleGridAndTextBox;
        var command = new RelayCommand(() => { });
        manager.RegisterShortcut(new ShortCut("Toggle dashes", ["Alt", "Decimal"], category, command));

        var e = KeyEvent(Key.Decimal, PhysicalKey.NumPadDecimal, KeyModifiers.Alt);
        manager.OnKeyPressed(null, e);

        Assert.Same(command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void AltGrTypingDoesNotCompleteShortcuts()
    {
        var manager = new ShortcutManager();
        var category = ShortcutCategory.SubtitleGridAndTextBox;
        var command = new RelayCommand(() => { });
        manager.RegisterShortcut(new ShortCut("Italic", ["Control", "I"], category, command));
        manager.RegisterShortcut(new ShortCut("AltGr E", ["Control", "Alt", "E"], category, command));

        var i = KeyEvent(Key.I, PhysicalKey.I, KeyModifiers.None);
        manager.OnKeyPressed(null, i);

        var syntheticControl = KeyEvent(Key.LeftCtrl, PhysicalKey.ControlLeft, KeyModifiers.Control);
        manager.OnKeyPressed(null, syntheticControl);
        Assert.Null(manager.CheckShortcuts(syntheticControl, category.ToString()));

        // Keep physical right Alt authoritative even if the logical key differs.
        var altGr = KeyEvent(Key.LeftAlt, PhysicalKey.AltRight, KeyModifiers.Control | KeyModifiers.Alt);
        manager.OnKeyPressed(null, altGr);
        Assert.Null(manager.CheckShortcuts(altGr, category.ToString()));

        manager.OnKeyReleased(
            null,
            KeyEvent(Key.I, PhysicalKey.I, KeyModifiers.Control | KeyModifiers.Alt));
        var e = KeyEvent(Key.E, PhysicalKey.E, KeyModifiers.Control | KeyModifiers.Alt);
        manager.OnKeyPressed(null, e);
        var altGrCommand = manager.CheckShortcuts(e, category.ToString());
        if (OperatingSystem.IsWindows())
        {
            Assert.Null(altGrCommand);
        }
        else
        {
            Assert.Same(command, altGrCommand);
        }

        manager.ClearKeys();
        manager.OnKeyPressed(null, e);
        Assert.Same(command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void ShiftAltGrTypingDoesNotCompleteShortcut()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var manager = new ShortcutManager();
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        manager.RegisterShortcut(new ShortCut(
            "Save language file",
            ["Control", "Alt", "Shift", "L"],
            category,
            command));

        var shift = KeyEvent(Key.LeftShift, PhysicalKey.ShiftLeft, KeyModifiers.Shift);
        manager.OnKeyPressed(null, shift);
        var syntheticControl = KeyEvent(
            Key.LeftCtrl,
            PhysicalKey.ControlLeft,
            KeyModifiers.Control | KeyModifiers.Shift);
        manager.OnKeyPressed(null, syntheticControl);
        var altGr = KeyEvent(
            Key.LeftAlt,
            PhysicalKey.AltRight,
            KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift);
        manager.OnKeyPressed(null, altGr);
        var l = KeyEvent(
            Key.L,
            PhysicalKey.L,
            KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift);
        manager.OnKeyPressed(null, l);

        Assert.Null(manager.CheckShortcuts(l, category.ToString()));
    }

    [Fact]
    public void AltGrShortcutFiresOnlyFromAltGr()
    {
        var manager = new ShortcutManager();
        var category = ShortcutCategory.General;
        var altGrCommand = new RelayCommand(() => { });
        var controlAltCommand = new RelayCommand(() => { });
        manager.RegisterShortcut(new ShortCut("AltGr+E", [ShortcutManager.AltGrToken, "E"], category, altGrCommand));
        manager.RegisterShortcut(new ShortCut("Ctrl+Alt+E", ["Ctrl", "Alt", "E"], category, controlAltCommand));

        // Windows AltGr: synthetic LeftCtrl, then physical right Alt.
        manager.OnKeyPressed(null, KeyEvent(Key.LeftCtrl, PhysicalKey.ControlLeft, KeyModifiers.Control));
        manager.OnKeyPressed(null, KeyEvent(Key.RightAlt, PhysicalKey.AltRight, KeyModifiers.Control | KeyModifiers.Alt));
        var e = KeyEvent(Key.E, PhysicalKey.E, KeyModifiers.Control | KeyModifiers.Alt);
        manager.OnKeyPressed(null, e);
        Assert.Same(OperatingSystem.IsWindows() ? altGrCommand : controlAltCommand, manager.CheckShortcuts(e, category.ToString()));

        // Left Ctrl + left Alt stays a plain Ctrl+Alt chord.
        manager.ClearKeys();
        manager.OnKeyPressed(null, KeyEvent(Key.LeftCtrl, PhysicalKey.ControlLeft, KeyModifiers.Control));
        manager.OnKeyPressed(null, KeyEvent(Key.LeftAlt, PhysicalKey.AltLeft, KeyModifiers.Control | KeyModifiers.Alt));
        manager.OnKeyPressed(null, e);
        Assert.Same(controlAltCommand, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void OrderKeysPlacesAltGrAfterAlt()
    {
        Assert.Equal(
            ["Ctrl", "Alt", ShortcutManager.AltGrToken, "Shift", "E"],
            ShortcutManager.OrderKeys(["E", "Shift", ShortcutManager.AltGrToken, "Alt", "Ctrl"]));
    }

    [Fact]
    public void MissingAltGrKeyUpDoesNotBlockLaterLeftControlAltShortcut()
    {
        var manager = new ShortcutManager();
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        manager.RegisterShortcut(new ShortCut("Left Ctrl+Alt+E", ["Control", "Alt", "E"], category, command));

        var altGr = KeyEvent(Key.RightAlt, PhysicalKey.AltRight, KeyModifiers.Control | KeyModifiers.Alt);
        manager.OnKeyPressed(null, altGr);

        var leftControl = KeyEvent(Key.LeftCtrl, PhysicalKey.ControlLeft, KeyModifiers.Control);
        manager.OnKeyPressed(null, leftControl);
        var leftAlt = KeyEvent(Key.LeftAlt, PhysicalKey.AltLeft, KeyModifiers.Control | KeyModifiers.Alt);
        manager.OnKeyPressed(null, leftAlt);
        var e = KeyEvent(Key.E, PhysicalKey.E, KeyModifiers.Control | KeyModifiers.Alt);
        manager.OnKeyPressed(null, e);

        Assert.Same(command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void ModifierOnlyShortcutStillWorks()
    {
        var manager = new ShortcutManager();
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        manager.RegisterShortcut(new ShortCut("Control only", ["Control"], category, command));

        var control = KeyEvent(Key.LeftCtrl, PhysicalKey.ControlLeft, KeyModifiers.Control);
        manager.OnKeyPressed(null, control);

        Assert.Same(command, manager.CheckShortcuts(control, category.ToString()));
    }

    [Fact]
    public void ContinuousShortcutsWhileHoldingModifierWorkFluently()
    {
        var manager = new ShortcutManager();
        var category = ShortcutCategory.General;
        var undo = new RelayCommand(() => { });
        var redo = new RelayCommand(() => { });
        manager.RegisterShortcut(new ShortCut("Undo", ["Control", "Z"], category, undo));
        manager.RegisterShortcut(new ShortCut("Redo", ["Control", "Y"], category, redo));

        // 1. Hold Ctrl
        var ctrl = KeyEvent(Key.LeftCtrl, PhysicalKey.ControlLeft, KeyModifiers.Control);
        manager.OnKeyPressed(null, ctrl);

        // 2. Press Z -> Undo
        var z = KeyEvent(Key.Z, PhysicalKey.Z, KeyModifiers.Control);
        manager.OnKeyPressed(null, z);
        Assert.Same(undo, manager.CheckShortcuts(z, category.ToString()));

        // 3. While still holding Ctrl, press Y -> Redo (even if Z key-up wasn't fired yet)
        var y = KeyEvent(Key.Y, PhysicalKey.Y, KeyModifiers.Control);
        manager.OnKeyPressed(null, y);
        Assert.Same(redo, manager.CheckShortcuts(y, category.ToString()));

        // 4. While still holding Ctrl, press Z again -> Undo
        manager.OnKeyPressed(null, z);
        Assert.Same(undo, manager.CheckShortcuts(z, category.ToString()));

        // 5. Key auto-repeat: pressing Z again without key-up
        manager.OnKeyPressed(null, z);
        Assert.Same(undo, manager.CheckShortcuts(z, category.ToString()));
    }
}
