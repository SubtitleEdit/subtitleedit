using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Options.Shortcuts;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

/// <summary>
/// #11655: Toggle play/pause bound to Numpad 5 did not fire on macOS. Avalonia
/// reports the centre numpad key there as Key.Clear with
/// PhysicalKey.NumPad5, so <see cref="ShortcutManager.GetShortcutKeyName"/>
/// dispatches the token "NumPadClear" - never the "NumPad5" a binding stores
/// when picked from the shortcuts dropdown (or captured with NumLock on).
/// The old collapse fallback mapped "NumPadClear" only onto "Clear".
/// Fix: the collapse stage maps "NumPadClear" onto "NumPad5" (the physical
/// key's digit identity), with "Clear" kept as a final fallback so a legacy
/// "Clear" binding keeps firing from that key. A captured "NumPadClear"
/// binding still wins via the primary hash.
/// </summary>
public class ShortcutsNumPad5ClearTests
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

    // macOS reports the centre numpad key as Key.Clear / PhysicalKey.NumPad5.
    private static KeyEventArgs MacNumPad5Off => KeyEvent(Key.Clear, PhysicalKey.NumPad5, KeyModifiers.None);

    private static ShortcutManager ManagerWith(string name, List<string> keys, ShortcutCategory category, IRelayCommand command)
    {
        var manager = new ShortcutManager();
        manager.RegisterShortcut(new ShortCut(name, keys, category, command));
        return manager;
    }

    [Fact]
    public void NumPad5BindingFiresFromMacClearKey()
    {
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        var manager = ManagerWith("Toggle play/pause", ["NumPad5"], category, command);

        var e = MacNumPad5Off;
        manager.OnKeyPressed(null, e);

        Assert.Same(command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void NumPad5ChordFiresFromMacClearKey()
    {
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        var manager = ManagerWith("Toggle play/pause", ["Control", "NumPad5"], category, command);

        var e = KeyEvent(Key.Clear, PhysicalKey.NumPad5, KeyModifiers.Control);
        manager.OnKeyPressed(null, e);

        Assert.Same(command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void ShiftNumPad5BindingFiresFromMacClearKey()
    {
        // Same collapse as the Ctrl chord above, with Shift instead of
        // Control: the collapse stage rewrites only the "NumPadClear"
        // token, so the Shift in the full hash is preserved.
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        var manager = ManagerWith("Shift action", ["Shift", "NumPad5"], category, command);

        var e = KeyEvent(Key.Clear, PhysicalKey.NumPad5, KeyModifiers.Shift);
        manager.OnKeyPressed(null, e);

        Assert.Same(command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void ShiftClearLegacyBindingFiresFromMacClearKey()
    {
        // Legacy final fallback with a modifier: only "Clear" bound (with
        // Shift), so stage 3 ("NumPad5") misses and stage 4 must still
        // match the full "Shift+Clear" hash from the mac centre key.
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        var manager = ManagerWith("Shift clear action", ["Shift", "Clear"], category, command);

        var e = KeyEvent(Key.Clear, PhysicalKey.NumPad5, KeyModifiers.Shift);
        manager.OnKeyPressed(null, e);

        Assert.Same(command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void NumPad5BindingStillFiresWithNumLockOn()
    {
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        var manager = ManagerWith("Toggle play/pause", ["NumPad5"], category, command);

        var e = KeyEvent(Key.NumPad5, PhysicalKey.NumPad5, KeyModifiers.None);
        manager.OnKeyPressed(null, e);

        Assert.Same(command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void CapturedNumPadClearBindingStillFiresFromMacClearKey()
    {
        // Binding captured on macOS before the fix stores "NumPadClear";
        // it must keep winning via the primary hash.
        var category = ShortcutCategory.General;
        var capturedCommand = new RelayCommand(() => { });
        var numPad5Command = new RelayCommand(() => { });
        var manager = new ShortcutManager();
        manager.RegisterShortcut(new ShortCut("Captured", ["NumPadClear"], category, capturedCommand));
        manager.RegisterShortcut(new ShortCut("Dropdown", ["NumPad5"], category, numPad5Command));

        var e = MacNumPad5Off;
        manager.OnKeyPressed(null, e);

        Assert.Same(capturedCommand, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void LegacyClearBindingStillFiresFromMacClearKey()
    {
        // A "Clear" binding (e.g. picked from the Key dropdown, which lists
        // Key.Clear) fired via the old "NumPadClear" -> "Clear" collapse.
        // Keep it working as the last fallback; HasShortcut("Clear") is
        // unaffected either way (it scans the stored keys literally).
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        var manager = ManagerWith("Clear action", ["Clear"], category, command);

        Assert.True(manager.HasShortcut("Clear"));

        var e = MacNumPad5Off;
        manager.OnKeyPressed(null, e);

        Assert.Same(command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void NumPad5BindingWinsOverLegacyClearBinding()
    {
        // Both aliases bound: the physical key's digit identity ("NumPad5",
        // as shown in the dropdown) takes precedence over the "Clear"
        // alias fallback.
        var category = ShortcutCategory.General;
        var clearCommand = new RelayCommand(() => { });
        var numPad5Command = new RelayCommand(() => { });
        var manager = new ShortcutManager();
        manager.RegisterShortcut(new ShortCut("Clear action", ["Clear"], category, clearCommand));
        manager.RegisterShortcut(new ShortCut("Toggle play/pause", ["NumPad5"], category, numPad5Command));

        var e = MacNumPad5Off;
        manager.OnKeyPressed(null, e);

        Assert.Same(numPad5Command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void TripleCollisionCapturedNumPadClearWinsThenNumPad5WinsWithoutCaptured()
    {
        // All three aliases bound at once: the captured "NumPadClear"
        // binding wins via the primary hash. Remove it (ClearShortcuts +
        // rebuild with only "NumPad5" and "Clear" re-registered) and the
        // collapse-stage "NumPad5" binding wins over the "Clear" fallback.
        var category = ShortcutCategory.General;
        var capturedCommand = new RelayCommand(() => { });
        var numPad5Command = new RelayCommand(() => { });
        var clearCommand = new RelayCommand(() => { });
        var manager = new ShortcutManager();
        manager.RegisterShortcut(new ShortCut("Captured", ["NumPadClear"], category, capturedCommand));
        manager.RegisterShortcut(new ShortCut("Toggle play/pause", ["NumPad5"], category, numPad5Command));
        manager.RegisterShortcut(new ShortCut("Clear action", ["Clear"], category, clearCommand));

        var e = MacNumPad5Off;
        manager.OnKeyPressed(null, e);
        Assert.Same(capturedCommand, manager.CheckShortcuts(e, category.ToString()));

        manager.ClearShortcuts();
        manager.RegisterShortcut(new ShortCut("Toggle play/pause", ["NumPad5"], category, numPad5Command));
        manager.RegisterShortcut(new ShortCut("Clear action", ["Clear"], category, clearCommand));

        manager.ClearKeys();
        var e2 = MacNumPad5Off;
        manager.OnKeyPressed(null, e2);
        Assert.Same(numPad5Command, manager.CheckShortcuts(e2, category.ToString()));
    }

    [Fact]
    public void MacClearKeyStillResolvesToNumPad5ForSingleKeyChecks()
    {
        // The text-box single-letter gate in MainViewModel keys off
        // TryGetSingleActiveKey, which uses GetShortcutKey: the physical
        // collapse to Key.NumPad5 was already correct (only dispatch missed).
        var manager = new ShortcutManager();
        manager.OnKeyPressed(null, MacNumPad5Off);

        Assert.True(manager.TryGetSingleActiveKey(out var key));
        Assert.Equal(Key.NumPad5, key);
    }

    [Fact]
    public void NumPadReturnBindingStillFires()
    {
        // Analogous-token guard: the numpad Enter key is unaffected by
        // NumLock and already dispatched as "NumPadReturn" (#default
        // Alt+NumPadReturn fullscreen binding depends on it).
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        var manager = ManagerWith("Fullscreen", ["Alt", "NumPadReturn"], category, command);

        var e = KeyEvent(Key.Return, PhysicalKey.NumPadEnter, KeyModifiers.Alt);
        manager.OnKeyPressed(null, e);

        Assert.Same(command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void NumPadAddBindingStillFires()
    {
        // Analogous-token guard: arithmetic operators keep their bare Key
        // names regardless of NumLock (see GetShortcutKeyName).
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        var manager = ManagerWith("Zoom", ["Shift", "Add"], category, command);

        var e = KeyEvent(Key.Add, PhysicalKey.NumPadAdd, KeyModifiers.Shift);
        manager.OnKeyPressed(null, e);

        Assert.Same(command, manager.CheckShortcuts(e, category.ToString()));
    }

    [Fact]
    public void NumPadDecimalBindingFiresWithNumLockOnButNotOff()
    {
        // Deliberately NOT the same pattern as NumPad5/Clear: with NumLock
        // off the numpad '.' key dispatches as "NumPadDelete", whose
        // collapse target "Delete" is a real main-keyboard key - numpad
        // Decimal and Delete stay independently bindable (#10934, #15317).
        var category = ShortcutCategory.General;
        var command = new RelayCommand(() => { });
        var manager = ManagerWith("Toggle dashes", ["NumPadDecimal"], category, command);

        var on = KeyEvent(Key.Decimal, PhysicalKey.NumPadDecimal, KeyModifiers.None);
        manager.OnKeyPressed(null, on);
        Assert.Same(command, manager.CheckShortcuts(on, category.ToString()));

        manager.ClearKeys();
        var off = KeyEvent(Key.Delete, PhysicalKey.NumPadDecimal, KeyModifiers.None);
        manager.OnKeyPressed(null, off);
        Assert.Null(manager.CheckShortcuts(off, category.ToString()));
    }

    [Fact]
    public void NumPadNavigationBindingsUnchanged()
    {
        // Guards for the other NumLock-off digits: navigation tokens stay
        // distinct and collapse onto their main-keyboard counterparts only
        // at the last fallback stage (#10934, #13194).
        var category = ShortcutCategory.General;
        var homeCommand = new RelayCommand(() => { });
        var numpadHomeCommand = new RelayCommand(() => { });
        var manager = new ShortcutManager();
        manager.RegisterShortcut(new ShortCut("Plain home", ["Ctrl", "Home"], category, homeCommand));
        manager.RegisterShortcut(new ShortCut("Numpad home", ["Ctrl", "NumPadHome"], category, numpadHomeCommand));

        var numpad7 = KeyEvent(Key.Home, PhysicalKey.NumPad7, KeyModifiers.Control);
        manager.OnKeyPressed(null, numpad7);
        Assert.Same(numpadHomeCommand, manager.CheckShortcuts(numpad7, category.ToString()));

        manager.ClearKeys();
        var numpad4 = KeyEvent(Key.Left, PhysicalKey.NumPad4, KeyModifiers.Control);
        manager.OnKeyPressed(null, numpad4);
        // No Left binding registered: the "Ctrl+NumPadLeft" token must not
        // fire the plain Home bindings - collapse only looks up its own key.
        Assert.Null(manager.CheckShortcuts(numpad4, category.ToString()));
    }
}
