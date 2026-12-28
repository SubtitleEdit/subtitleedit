using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Logic.Config;
using System;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

/// <summary>Edit the cue live and retain its initial text for Escape.</summary>
internal sealed class TimelineTextBox : TextBox
{
    protected override Type StyleKeyOverride => typeof(TextBox);

    internal static void Open(Grid host, MainViewModel vm, SubtitleLineViewModel cue, Rect bounds)
    {
        var original = cue.Text;
        var editor = new TimelineTextBox
        {
            Text = original,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontSize = TimelineTracks.FontSize,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(4, 0),
            Margin = new Thickness(bounds.X, bounds.Y, 0, 0),
            Width = bounds.Width,
            MinHeight = bounds.Height,
            MaxHeight = bounds.Height * 3,
        };
        AutomationProperties.SetName(editor, Se.Language.General.Text);
        Grid.SetRowSpan(editor, 2);
        host.Children.Add(editor);

        var lastApplied = original;
        var finished = false;

        void Apply(string text)
        {
            // A reload or another edit must not be overwritten by a stale editor.
            if (cue.Text == lastApplied && text != lastApplied && vm.UpdateTimelineText(cue, text))
            {
                lastApplied = text;
            }
        }

        // TextChanged is queued. Observe the property synchronously so even a last
        // keystroke immediately followed by Enter or Escape is handled in order.
        editor.PropertyChanged += (_, change) =>
        {
            if (!finished && change.Property == TextProperty)
            {
                Apply(editor.Text ?? string.Empty);
            }
        };

        void Finish(bool commit, bool restoreFocus)
        {
            if (finished)
            {
                return;
            }

            finished = true;
            if (!commit)
            {
                Apply(original);
            }

            vm.IsEditingTimelineText = false;
            host.Children.Remove(editor);
            if (restoreFocus)
            {
                vm.AudioVisualizer?.Focus();
            }
        }

        editor.GotFocus += (_, _) => vm.IsEditingTimelineText = true;
        editor.DetachedFromVisualTree += (_, _) =>
        {
            if (!finished)
            {
                finished = true;
                vm.IsEditingTimelineText = false;
            }
        };
        editor.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Enter or Key.Escape)
            {
                e.Handled = true;
                Finish(e.Key == Key.Enter, true);
            }
        }, RoutingStrategies.Tunnel);
        editor.LostFocus += (_, _) => Finish(true, false);
        Dispatcher.UIThread.Post(() =>
        {
            if (editor.Parent == host)
            {
                editor.Focus();
                editor.SelectAll();
            }
        }, DispatcherPriority.Input);
    }
}
