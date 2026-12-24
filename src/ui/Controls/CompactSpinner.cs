using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Nikse.SubtitleEdit.Logic;

namespace Nikse.SubtitleEdit.Controls;

/// <summary>
/// Gives TimeCodeUpDown and SecondsUpDown the editor field look (as in the ASSA editors): a soft
/// field background with a subtle border, and a narrow stacked up/down pair with no divider
/// instead of the two wide side-by-side buttons. The pair only shows while the pointer is over
/// the field or it has keyboard focus (it keeps its space, so the field never changes width);
/// Up/Down and the mouse wheel step the value either way.
/// The theme sets the panel orientation and button sizes inside its template, where they beat
/// any style, so they are changed here once the template is applied.
/// </summary>
internal static class CompactSpinner
{
    private const double ButtonWidth = 22;
    private const double CompactHeight = 26;

    internal static void Attach(ButtonSpinner spinner, bool compact = false)
    {
        spinner.Background = EditorChrome.FieldBrush;
        spinner.BorderBrush = EditorChrome.FieldBorderBrush;
        spinner.MinHeight = compact ? CompactHeight : 28;
        spinner.TemplateApplied -= OnTemplateApplied;
        spinner.TemplateApplied += OnTemplateApplied;
    }

    /// <summary>
    /// Same look for a plain <see cref="NumericUpDown"/> (e.g. the ASSA layer field in the main
    /// window), so it matches the time controls stacked above it.
    /// </summary>
    internal static void Attach(NumericUpDown upDown)
    {
        upDown.MinHeight = 28;
        upDown.CornerRadius = new Avalonia.CornerRadius(6);
        upDown.TemplateApplied -= OnNumericUpDownTemplateApplied;
        upDown.TemplateApplied += OnNumericUpDownTemplateApplied;
    }

    private static void OnNumericUpDownTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        if (e.NameScope.Find<ButtonSpinner>("PART_Spinner") is { } spinner)
        {
            spinner.IsTabStop = false;
            spinner.CornerRadius = new Avalonia.CornerRadius(6);
            Attach(spinner);
        }

        if (e.NameScope.Find<TextBox>("PART_TextBox") is { } textBox)
        {
            textBox.Padding = new Avalonia.Thickness(10, 2, 4, 2);
            textBox.Margin = new Avalonia.Thickness(0);
            textBox.VerticalContentAlignment = VerticalAlignment.Center;
            textBox.HorizontalContentAlignment = HorizontalAlignment.Left;
            textBox.BorderBrush = Brushes.Transparent;
            textBox.BorderThickness = new Avalonia.Thickness(0);
            textBox.Background = Brushes.Transparent;
            MakeInnerTextBoxBorderless(textBox);
        }
    }

    /// <summary>
    /// Keeps the text box inside the spinner from drawing a field of its own. Its BorderBrush,
    /// BorderThickness and Background are set locally, but Fluent 2's pointer-over and focus
    /// styles paint the template's PART_BorderElement from theme resources instead - a second
    /// rounded border plus a 2px accent underline inside the spinner's own border and underline.
    /// Overriding those resources on the text box (as Fluent 2's editable ComboBox does for its
    /// inner text box) leaves the spinner's single border and bottom line.
    /// </summary>
    internal static void MakeInnerTextBoxBorderless(TextBox textBox, bool compact = false)
    {
        if (compact)
        {
            textBox.MinHeight = 0;
            textBox.Padding = new Avalonia.Thickness(10, 0, 4, 0);
        }

        var resources = textBox.Resources;
        resources["TextControlBackgroundPointerOver"] = Brushes.Transparent;
        resources["TextControlBackgroundFocused"] = Brushes.Transparent;
        resources["TextControlBorderBrushPointerOver"] = Brushes.Transparent;
        resources["TextControlBorderBrushFocused"] = Brushes.Transparent;
        resources["TextControlThemeBorderThicknessFocused"] = new Avalonia.Thickness(0);
    }

    private static void OnTemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        var compact = sender is ButtonSpinner { MinHeight: CompactHeight };
        if (e.NameScope.Find<StackPanel>("PART_SpinnerPanel") is { } panel)
        {
            if (compact)
            {
                panel.Spacing = 0;
                panel.Margin = new Avalonia.Thickness(0);
            }
            panel.Orientation = Orientation.Vertical;
            panel.VerticalAlignment = VerticalAlignment.Center;

            if (sender is ButtonSpinner spinner)
            {
                void Update()
                {
                    var active = spinner.IsPointerOver || spinner.IsKeyboardFocusWithin;
                    panel.Opacity = active ? 1 : 0;
                    spinner.BorderBrush = active ? EditorChrome.SeparatorBrush : EditorChrome.FieldBorderBrush;
                }

                Update();
                spinner.PropertyChanged += (_, change) =>
                {
                    if (change.Property == InputElement.IsPointerOverProperty ||
                        change.Property == InputElement.IsKeyboardFocusWithinProperty)
                    {
                        Update();
                    }
                };
            }
        }

        foreach (var name in new[] { "PART_IncreaseButton", "PART_DecreaseButton" })
        {
            if (e.NameScope.Find<RepeatButton>(name) is { } button)
            {
                button.Width = ButtonWidth;
                button.MinWidth = 0;
                // Split the space inside the top and bottom borders between the two arrows.
                button.Height = compact ? 12 : 13;
                if (compact)
                {
                    button.Margin = new Avalonia.Thickness(0);
                }
                button.MinHeight = 0;
                button.Padding = new Avalonia.Thickness(0);
                button.BorderThickness = new Avalonia.Thickness(0);
                button.Background = Brushes.Transparent;
                button.Foreground = EditorChrome.IconBrush;
                button.RenderTransform = new ScaleTransform(0.8, 0.8);
            }
        }
    }
}
