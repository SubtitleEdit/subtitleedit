using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System.Collections.ObjectModel;
using System.Linq;
using static Nikse.SubtitleEdit.Features.Files.FormatProperties.FormatPropertiesChrome;

namespace Nikse.SubtitleEdit.Features.Files.FormatProperties.TimedTextImsc11Properties;

internal static class ImscRegionPanel
{
    internal static Control Create(ImscRegionEditor editor)
    {
        var g = Se.Language.General;
        var f = Se.Language.File;
        var preset = Combo(UiUtil.MakeComboBox(editor.Presets, editor, nameof(editor.Preset)), g.Preset, 160);
        preset.Width = 160;
        var name = EditorChrome.AsTextField(UiUtil.MakeTextBox(246, editor, nameof(editor.Name)), f.RegionPresetName);
        name.PlaceholderText = f.RegionPresetName;
        var apply = UiUtil.MakeButton(g.Apply, editor.ApplyPresetCommand);
        var delete = UiUtil.MakeButton(g.Delete, editor.DeletePresetCommand);
        var save = UiUtil.MakeButton(f.RegionSavePreset, editor.SavePresetCommand);
        var presets = MakeRows(MakeActions(preset, apply, delete), MakeActions(name, save));

        var ids = new ObservableCollection<string>(editor.Regions.Select(r => r.Id));
        var region = Combo(new ComboBox { ItemsSource = ids, Width = 240 }, g.Region, 240);
        NumericUpDown Field(string title) => Number(UiUtil.MakeNumericUpDownThreeDecimals(0, 100, 106, editor), title, 106);
        var x = Field(g.Left);
        var y = Field(g.Top);
        var width = Field(g.Width);
        var height = Field(g.Height);
        var display = Combo(new ComboBox { ItemsSource = new[] { "", "before", "center", "after" } }, f.RegionDisplayAlign, 143);
        var text = Combo(new ComboBox { ItemsSource = new[] { "", "start", "center", "end", "left", "right", "justify" } }, f.RegionTextAlign, 143);

        var box = new Border
        {
            BorderBrush = EditorChrome.AccentBrush, BorderThickness = new Thickness(1.5),
            Background = EditorChrome.AccentSoftBrush,
        };
        var frame = new Canvas { Width = 320, Height = 180, Background = Brushes.Black, ClipToBounds = true, Children = { box } };
        var hint = Hint("", 365);
        static TextBlock Label(string title)
        {
            var label = Unit(title + " %");
            label.MinWidth = 63;
            return label;
        }

        var fields = MakeRows(
            MakeActions(Label(g.Left), x, Label(g.Top), y),
            MakeActions(Label(g.Width), width, Label(g.Height), height),
            Row(f.RegionDisplayAlign, display),
            Row(f.RegionTextAlign, text));
        var panel = new StackPanel
        {
            Children =
            {
                EditorChrome.MakeEditorSection(g.Region, MakeRows(Row(g.Region, region), frame, fields, hint), first: true),
                EditorChrome.MakeEditorSection(g.Preset, presets),
            },
        };

        var refreshing = false;
        void Refresh()
        {
            refreshing = true;
            var r = editor.Selected;
            foreach (var item in editor.Regions)
            {
                if (!ids.Contains(item.Id))
                {
                    ids.Add(item.Id);
                }
            }

            region.SelectedItem = r?.Id;
            fields.IsEnabled = r != null;
            frame.IsVisible = r != null;
            var valid = editor.Regions.All(item => item.FitsFrame);
            region.IsEnabled = valid;
            hint.IsVisible = r == null || !valid;
            hint.Text = r == null ? f.RegionPercentOnly : f.RegionBoundsError;
            if (r != null)
            {
                x.Value = r.X;
                y.Value = r.Y;
                width.Value = r.Width;
                height.Value = r.Height;
                display.SelectedItem = r.DisplayAlign;
                text.SelectedItem = r.TextAlign;
                Canvas.SetLeft(box, (double)r.X * frame.Width / 100);
                Canvas.SetTop(box, (double)r.Y * frame.Height / 100);
                box.Width = (double)r.Width * frame.Width / 100;
                box.Height = (double)r.Height * frame.Height / 100;
            }

            apply.IsEnabled = delete.IsEnabled = editor.Preset != null;
            save.IsEnabled = valid && r != null && !string.IsNullOrWhiteSpace(editor.Name);
            refreshing = false;
        }

        void Update()
        {
            if (!refreshing && editor.Selected is { } r)
            {
                editor.Update(r with
                {
                    X = x.Value ?? r.X, Y = y.Value ?? r.Y,
                    Width = width.Value ?? r.Width, Height = height.Value ?? r.Height,
                    DisplayAlign = display.SelectedItem as string ?? r.DisplayAlign,
                    TextAlign = text.SelectedItem as string ?? r.TextAlign,
                });
            }
        }

        region.SelectionChanged += (_, _) =>
        {
            if (!refreshing)
            {
                editor.Selected = editor.Regions.FirstOrDefault(r => r.Id == region.SelectedItem as string);
            }
        };
        foreach (var field in new[] { x, y, width, height })
        {
            field.ValueChanged += (_, _) => Update();
        }
        display.SelectionChanged += (_, _) => Update();
        text.SelectionChanged += (_, _) => Update();
        editor.PropertyChanged += (_, _) => Refresh();
        Refresh();
        return panel;
    }
}
