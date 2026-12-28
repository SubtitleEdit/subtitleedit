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

/// <summary>A temporary editor over the cue. Keep a draft so Escape never changes the document.</summary>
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

        void Finish(bool commit, bool restoreFocus)
        {
            if (!host.Children.Remove(editor))
            {
                return;
            }

            var text = editor.Text ?? string.Empty;
            if (commit && text != original && cue.Text == original && vm.Subtitles.Contains(cue))
            {
                vm.CommitTimelineText(cue, text);
            }
            if (restoreFocus)
            {
                vm.AudioVisualizer?.Focus();
            }
        }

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
