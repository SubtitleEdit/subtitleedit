using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Shared;

public enum MessageBoxResult
{
    None,
    OK,
    Cancel,
    Yes,
    No,
    Custom1,
    Custom2,
    Custom3,
    Custom4,
}

public enum MessageBoxButtons
{
    OK,
    OKCancel,
    YesNo,
    YesNoCancel,
    Cancel,
    Custom1,
    Custom2,
}

public enum MessageBoxIcon
{
    None,
    Information,
    Warning,
    Error,
    Question
}

public class MessageBox : Window
{
    private MessageBoxResult _result = MessageBoxResult.None;
    private readonly bool _hasCancel;
    private readonly bool _hasOnlyOk;
    private readonly bool _hasNo;
    private readonly StackPanel _buttonPanel;
    private readonly ToggleSwitch? _doNotAskAgainCheckBox;
    private readonly KeyPressTracker _enterTracker = new();
    private readonly KeyPressTracker _spaceTracker = new();
    private readonly KeyPressTracker _accessKeyTracker = new();
    private Key _accessKeyDown = Key.None;
    private long _openedTimestamp;

    private bool IsInStartupGuardPeriod()
    {
        return _openedTimestamp == 0 || Stopwatch.GetElapsedTime(_openedTimestamp) < TimeSpan.FromMilliseconds(200);
    }

    // Decides whether a Space/Enter release may activate the focused button. OS key auto-repeat
    // delivers ordinary KeyDowns, so a single event can't tell a key still held from before this
    // window opened apart from a fresh press - but the pattern can: repeats of a pre-held key
    // arrive at the repeat interval (~30-90 ms), while a fresh press that starts repeating waits
    // the initial repeat delay (>= ~225 ms even at the fastest common OS setting) between its
    // first and second KeyDown. A lone KeyDown released within 50 ms is a repeat-then-release
    // slip, not a human tap. A swallowed release costs one extra key press; a leaked one answers
    // a question the user never saw.
    private sealed class KeyPressTracker
    {
        private int _keyDownCount;
        private long _firstKeyDownTimestamp;
        private bool _heldFromBeforeOpen;

        public void OnKeyDown()
        {
            _keyDownCount++;
            if (_keyDownCount == 1)
            {
                _firstKeyDownTimestamp = Stopwatch.GetTimestamp();
            }
            else if (_keyDownCount == 2 &&
                     Stopwatch.GetElapsedTime(_firstKeyDownTimestamp) < TimeSpan.FromMilliseconds(225))
            {
                _heldFromBeforeOpen = true;
            }
        }

        public bool IsFreshTapOnKeyUp()
        {
            var isFreshTap = _keyDownCount > 0 && !_heldFromBeforeOpen &&
                             (_keyDownCount > 1 ||
                              Stopwatch.GetElapsedTime(_firstKeyDownTimestamp) >= TimeSpan.FromMilliseconds(50));
            Reset();
            return isFreshTap;
        }

        public void Reset()
        {
            _keyDownCount = 0;
            _heldFromBeforeOpen = false;
        }
    }

    internal MessageBox(string title, string message, MessageBoxButtons buttons, MessageBoxIcon icon, string? custom1 = null, string? custom2 = null, string? custom3 = null, string? custom4 = null, string? doNotAskAgainText = null, MessageBoxResult? defaultResult = null, string? hint = null)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Title = title;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        MinWidth = 400;
        MinHeight = 180;
        MaxWidth = 900;
        MaxHeight = 700;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Dialog);

        var message1 = string.IsNullOrEmpty(hint) ? message : message.TrimEnd() + Environment.NewLine + Environment.NewLine + hint;

        // The message on the panel, the buttons in the button bar below it - the editor look
        var grid = new Grid
        {
            Margin = new Thickness(8, 8, 8, 10),
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Star },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
            },
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star },
            }
        };

        // Icon (optional)
        var iconImage = new Image
        {
            Width = 48,
            Height = 48,
            Margin = new Thickness(10)
        };

        if (icon != MessageBoxIcon.None)
        {
            // Theme images are unpacked from Themes.zip into Se.ThemesFolder at start-up; a path
            // relative to the working directory never resolved, so no icon was ever shown here.
            try
            {
                iconImage.Source = ThemeIcon.LoadForTheme(UiTheme.ImageFolder, icon.ToString());
            }
            catch
            {
                Se.LogError($"Could not load message box icon \"{icon}\" from \"{UiTheme.ImageFolder}\".");
            }

            grid.Children.Add(iconImage);
            Grid.SetRow(iconImage, 0);
            Grid.SetColumn(iconImage, 0);
        }

        var textBlock = new TextBlock
        {
            Text = message,
            Margin = new Thickness(10),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Height = double.NaN,
            Width = double.NaN,
            MaxWidth = 700, // wrap long messages instead of growing the window unbounded
        };

        Control messageControl = textBlock;
        if (message.Length > 1000)
        {
            messageControl = new ScrollViewer
            {
                Width = double.NaN,
                Height = double.NaN,
                MaxHeight = 400,
                Margin = new Thickness(10),
                Content = textBlock
            };
        }

        if (!string.IsNullOrEmpty(hint))
        {
            // A dim hint under the message - e.g. the GPU that was detected and the build that
            // fits it, above the build buttons (#16944).
            var hintBlock = EditorChrome.MakeHint(hint, 12);
            hintBlock.Margin = new Thickness(10, 0, 10, 10);
            hintBlock.MaxWidth = 700;
            textBlock.Margin = new Thickness(10, 10, 10, 8);
            messageControl = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children = { messageControl, hintBlock },
            };
        }

        grid.Children.Add(messageControl);
        Grid.SetRow(messageControl, 0);
        Grid.SetColumn(messageControl, 1);

        if (!string.IsNullOrEmpty(doNotAskAgainText))
        {
            // An on/off switch like the other dialogs' options
            _doNotAskAgainCheckBox = new ToggleSwitch
            {
                OnContent = null,
                OffContent = null,
                MinWidth = 0,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Avalonia.Automation.AutomationProperties.SetName(_doNotAskAgainCheckBox, doNotAskAgainText);
            var doNotAskAgainRow = EditorChrome.MakeSwitchRow(_doNotAskAgainCheckBox, doNotAskAgainText);
            doNotAskAgainRow.Margin = new Thickness(10, 0, 10, 0);
            doNotAskAgainRow.HorizontalAlignment = HorizontalAlignment.Left;
            grid.Children.Add(doNotAskAgainRow);
            Grid.SetRow(doNotAskAgainRow, 1);
            Grid.SetColumn(doNotAskAgainRow, 1);
        }

        var buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10,
        };
        _buttonPanel = buttonPanel;

        Button? defaultButton = null;
        foreach (var (result, isDefault) in GetButtonLayout(buttons, custom1, custom2, custom3, custom4, defaultResult))
        {
            var btn = UiUtil.MakeButton(GetButtonText(result, custom1, custom2, custom3, custom4));
            btn.Margin = new Thickness(0);
            if (isDefault)
            {
                btn.Classes.Add("primary"); // the default choice, focused below
                defaultButton = btn;
            }

            btn.Click += (_, _) => { _result = result; Close(_result); };
            buttonPanel.Children.Add(btn);
        }

        _hasOnlyOk = buttons == MessageBoxButtons.OK;
        _hasCancel = buttons is MessageBoxButtons.OKCancel or MessageBoxButtons.YesNoCancel or MessageBoxButtons.Cancel;
        _hasNo = buttons == MessageBoxButtons.YesNo;

        var buttonBar = EditorChrome.WrapButtonBar(buttonPanel);

        if (!string.IsNullOrEmpty(custom1) ||  !string.IsNullOrEmpty(custom2))
        {
            _hasOnlyOk = false;
        }

        var root = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(buttonBar, Dock.Bottom);
        root.Children.Add(buttonBar);
        root.Children.Add(new Border { Background = EditorChrome.PanelBrush, Child = grid });
        Content = root;

        var contextMenu = new MenuFlyout
        {
            Items =
            {
                new MenuItem
                {
                    Header = Se.Language.General.CopyTextToClipboard,
                    Command = new RelayCommand(async() =>
                    {
                        await ClipboardHelper.SetTextAsync(this, message1);
                    })
                }
            }
        };
        grid.ContextFlyout = contextMenu;
        UiUtil.AttachMacContextFlyoutHandler(this, grid);

        // Focus the default button (the first custom choice, else Yes or OK), like classic Win32
        // message boxes: Space/Enter accepts, Escape cancels, arrow keys move focus. That makes
        // the key that opened this dialog a hazard: Avalonia's Button clicks on Space KeyUp
        // without checking it also saw the KeyDown, and a key still held from the previous
        // dialog starts OS auto-repeating into this window after the initial repeat delay -
        // either would answer Yes/OK by accident. Guard three ways: swallow Space/Enter for the
        // first 200 ms after opening, click Enter on KeyUp ourselves (instead of Avalonia's
        // KeyDown click, which an auto-repeat would fire directly), and only accept a release
        // whose press pattern looks like a fresh tap made inside this window (KeyPressTracker).
        Opened += (_, _) => _openedTimestamp = Stopwatch.GetTimestamp();
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Space or Key.Enter && IsInStartupGuardPeriod())
            {
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                _enterTracker.OnKeyDown();
                e.Handled = true; // no KeyDown click - the KeyUp handler below clicks instead
            }
            else if (e.Key == Key.Space)
            {
                _spaceTracker.OnKeyDown();
            }
            else if (e.KeyModifiers == KeyModifiers.None && FindAccessKeyButton(e.Key) != null)
            {
                // A bare access letter answers like a classic Win32 message box (Y/N/O, #17601).
                // The dialog has no text input, so plain letters are free. Click on KeyUp behind
                // the same fresh-tap gate as Enter, so a letter shortcut still held from the
                // window that opened this dialog does not answer it.
                e.Handled = true;
                if (IsInStartupGuardPeriod())
                {
                    _accessKeyTracker.Reset();
                    _accessKeyDown = Key.None;
                }
                else
                {
                    if (_accessKeyDown != e.Key)
                    {
                        _accessKeyTracker.Reset();
                        _accessKeyDown = e.Key;
                    }

                    _accessKeyTracker.OnKeyDown();
                }
            }
        }, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) =>
        {
            if (e.Key is Key.Space or Key.Enter && IsInStartupGuardPeriod())
            {
                e.Handled = true;
                _enterTracker.Reset();
                _spaceTracker.Reset();
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (_enterTracker.IsFreshTapOnKeyUp() && FocusManager?.GetFocusedElement() is Button focusedButton)
                {
                    focusedButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
            }
            else if (e.Key == Key.Space && !_spaceTracker.IsFreshTapOnKeyUp())
            {
                e.Handled = true; // Button clicks Space on KeyUp; block releases that fail the gate
            }
            else if (e.Key != Key.None && e.Key == _accessKeyDown)
            {
                e.Handled = true;
                _accessKeyDown = Key.None;
                if (!IsInStartupGuardPeriod() && _accessKeyTracker.IsFreshTapOnKeyUp() &&
                    FindAccessKeyButton(e.Key) is { } accessKeyButton)
                {
                    accessKeyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                else
                {
                    _accessKeyTracker.Reset();
                }
            }
        }, RoutingStrategies.Tunnel);
        Activated += delegate
        {
            // Re-armed on every activation: alt-tabbing back can bring a held key's auto-repeat
            // along. The initial focus below is deliberately not part of this - it must happen
            // once, so arrow-key navigation survives a focus round-trip to another window.
            _openedTimestamp = Stopwatch.GetTimestamp();
        };
        UiUtil.FocusOnFirstActivation(this, () => (defaultButton ?? buttonPanel.Children[0]).Focus());
        Deactivated += delegate
        {
            // Key releases go to the newly focused window, so presses counted here would
            // otherwise linger and mis-classify the next press after refocus.
            _enterTracker.Reset();
            _spaceTracker.Reset();
            _accessKeyTracker.Reset();
            _accessKeyDown = Key.None;
        };

        UiTheme.ApplyScaleToWindow(this);
    }

    /// <summary>
    /// The enabled button whose access key (the letter after `_` in its label, Alt+letter) is
    /// <paramref name="key"/>; the first one wins if two labels share a letter.
    /// </summary>
    internal Button? FindAccessKeyButton(Key key)
    {
        foreach (var button in _buttonPanel.Children.OfType<Button>())
        {
            if (button.HotKey is { KeyModifiers: KeyModifiers.Alt } gesture && gesture.Key == key &&
                button.IsEffectivelyEnabled)
            {
                return button;
            }
        }

        return null;
    }

    /// <summary>
    /// The buttons left to right, in the platform's order (<see cref="EditorChrome.IsPrimaryButtonFirst"/>).
    /// The default (primary, initially focused) button sits on the primary edge - far left on
    /// Windows, far right on macOS/Linux - with Yes/No/Cancel mirrored around it and the other
    /// custom choices kept in the order given:
    /// <list type="bullet">
    /// <item>Windows: default, other customs, Yes/OK, No, Cancel - e.g. Yes, No, Cancel /
    /// CUDA, Vulkan, CPU, Cancel / Never ask, Yes, No</item>
    /// <item>macOS/Linux: Cancel, No, Yes/OK, other customs, default - e.g. Cancel, No, Yes /
    /// Cancel, Vulkan, CPU, CUDA / No, Yes, Never ask</item>
    /// </list>
    /// The default is the first custom choice when there is one, else Yes/OK, else Cancel. A
    /// caller that knows which choice fits (the build a GPU check recommends, #16944) passes it as
    /// <paramref name="preferredDefault"/>; it is used when it is one of the buttons shown, and
    /// ignored otherwise. A default that dismisses (Cancel, No) stays where it is rather than
    /// moving to the primary edge. <paramref name="primaryFirst"/> overrides the platform
    /// convention (for tests).
    /// </summary>
    internal static IReadOnlyList<(MessageBoxResult Result, bool IsDefault)> GetButtonLayout(
        MessageBoxButtons buttons,
        string? custom1 = null,
        string? custom2 = null,
        string? custom3 = null,
        string? custom4 = null,
        MessageBoxResult? preferredDefault = null,
        bool? primaryFirst = null)
    {
        var customs = new[]
            {
                (custom1, MessageBoxResult.Custom1),
                (custom2, MessageBoxResult.Custom2),
                (custom3, MessageBoxResult.Custom3),
                (custom4, MessageBoxResult.Custom4),
            }
            .Where(c => !string.IsNullOrEmpty(c.Item1))
            .Select(c => c.Item2)
            .ToList();

        MessageBoxResult? positive = buttons switch
        {
            MessageBoxButtons.OK or MessageBoxButtons.OKCancel => MessageBoxResult.OK,
            MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel => MessageBoxResult.Yes,
            _ => null,
        };

        var dismissing = new List<MessageBoxResult>(); // Windows order: No, Cancel
        if (buttons is MessageBoxButtons.YesNo or MessageBoxButtons.YesNoCancel)
        {
            dismissing.Add(MessageBoxResult.No);
        }

        if (buttons is MessageBoxButtons.OKCancel or MessageBoxButtons.YesNoCancel or MessageBoxButtons.Cancel)
        {
            dismissing.Add(MessageBoxResult.Cancel);
        }

        var all = new List<MessageBoxResult>(customs);
        if (positive != null)
        {
            all.Add(positive.Value);
        }

        all.AddRange(dismissing);
        var defaultResult = preferredDefault != null && all.Contains(preferredDefault.Value)
            ? preferredDefault.Value
            : customs.Count > 0 ? customs[0] : positive ?? all.FirstOrDefault();
        var defaultOnEdge = defaultResult is not (MessageBoxResult.Cancel or MessageBoxResult.No);

        // The other custom choices keep the order given on both platforms, so a row like
        // CPU, Vulkan, CUDA still reads in that order whichever one is the default.
        var otherCustoms = customs.Where(c => !defaultOnEdge || c != defaultResult).ToList();
        var results = new List<MessageBoxResult>();
        if (primaryFirst ?? EditorChrome.IsPrimaryButtonFirst)
        {
            // Windows: default, other customs, Yes/OK, No, Cancel.
            if (defaultOnEdge)
            {
                results.Add(defaultResult);
            }

            results.AddRange(otherCustoms);
            if (positive != null && (!defaultOnEdge || positive != defaultResult))
            {
                results.Add(positive.Value);
            }

            results.AddRange(dismissing);
        }
        else
        {
            // macOS/Linux: Cancel, No, Yes/OK, other customs, default.
            results.AddRange(Enumerable.Reverse(dismissing));
            if (positive != null && (!defaultOnEdge || positive != defaultResult))
            {
                results.Add(positive.Value);
            }

            results.AddRange(otherCustoms);
            if (defaultOnEdge)
            {
                results.Add(defaultResult);
            }
        }

        return results.Select(r => (r, r == defaultResult)).ToList();
    }

    private static string GetButtonText(MessageBoxResult result, string? custom1, string? custom2, string? custom3, string? custom4) => result switch
    {
        MessageBoxResult.OK => Se.Language.General.Ok,
        MessageBoxResult.Cancel => Se.Language.General.Cancel,
        MessageBoxResult.Yes => Se.Language.General.Yes,
        MessageBoxResult.No => Se.Language.General.No,
        MessageBoxResult.Custom1 => custom1!,
        MessageBoxResult.Custom2 => custom2!,
        MessageBoxResult.Custom3 => custom3!,
        MessageBoxResult.Custom4 => custom4!,
        _ => result.ToString(),
    };

    public static async Task<MessageBoxResult> Show(
        Window owner,
        string title,
        string message,
        MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.None,
        string? custom1 = null,
        string? custom2 = null,
        string? custom3 = null,
        string? custom4 = null,
        MessageBoxResult? defaultResult = null,
        string? hint = null)
    {
        var msgBox = new MessageBox(title, message, buttons, icon, custom1, custom2, custom3, custom4, defaultResult: defaultResult, hint: hint);

        // The shared modal plumbing: kept above the undocked tool windows (#12268), undocked
        // topmost suspended, and OS activation enforced while open - without the latter the box
        // was drawn on top but never activated on Windows in undocked mode: gray buttons, no
        // keyboard focus (#13325/#13405).
        return await WindowService.ShowModalAsync<MessageBoxResult>(owner, msgBox);
    }

    /// <summary>
    /// A build-choice prompt: <see cref="Show"/> with the GPU hint under the message and the
    /// recommended build's button as the default (#16944).
    /// </summary>
    public static Task<MessageBoxResult> Show(
        Window owner,
        string title,
        string message,
        GpuBuildPrompt gpuHint,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        string? custom1,
        string? custom2 = null,
        string? custom3 = null,
        string? custom4 = null)
    {
        return Show(owner, title, message, buttons, icon, custom1, custom2, custom3, custom4, gpuHint.DefaultButton, gpuHint.Hint);
    }

    /// <summary>
    /// Like <see cref="Show"/>, with a "Do not ask again" style check box under the message.
    /// The caller decides what to persist; the check box state is returned unchanged even when
    /// the box was cancelled, so callers should ignore it for a Cancel/None result.
    /// </summary>
    public static async Task<(MessageBoxResult Result, bool DoNotAskAgain)> ShowWithDoNotAskAgain(
        Window owner,
        string title,
        string message,
        string doNotAskAgainText,
        MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.None,
        string? custom1 = null,
        string? custom2 = null,
        string? custom3 = null,
        string? custom4 = null)
    {
        var msgBox = new MessageBox(title, message, buttons, icon, custom1, custom2, custom3, custom4, doNotAskAgainText);
        var result = await WindowService.ShowModalAsync<MessageBoxResult>(owner, msgBox);
        return (result, msgBox._doNotAskAgainCheckBox?.IsChecked == true);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key == Key.Escape && _hasCancel)
        {
            _result = MessageBoxResult.Cancel;
            Close(_result);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _hasNo)
        {
            _result = MessageBoxResult.No;
            Close(_result);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _hasOnlyOk)
        {
            _result = MessageBoxResult.OK;
            Close(_result);
            e.Handled = true;
        }
        else if (e.Key is Key.Left or Key.Up or Key.Right or Key.Down)
        {
            MoveButtonFocus(e.Key is Key.Right or Key.Down ? 1 : -1);
            e.Handled = true;
        }
    }

    private void MoveButtonFocus(int direction)
    {
        var buttons = _buttonPanel.Children;
        if (buttons.Count == 0)
        {
            return;
        }

        var focused = FocusManager?.GetFocusedElement();
        var index = -1;
        for (var i = 0; i < buttons.Count; i++)
        {
            if (ReferenceEquals(buttons[i], focused))
            {
                index = i;
                break;
            }
        }

        index = index < 0
            ? (direction > 0 ? 0 : buttons.Count - 1)
            : (index + direction + buttons.Count) % buttons.Count;

        // NavigationMethod.Directional makes the focus adorner visible, like tabbing does
        buttons[index].Focus(NavigationMethod.Directional);
    }
}
