using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.Media;
using Optris.Icons.Avalonia;
using System;
using Path = System.IO.Path;

namespace Nikse.SubtitleEdit.Features.Video.RemuxVideo;

internal sealed class DvdCreatedWindow : Window
{
    public DvdCreatedWindow(DvdProject project, DvdResult result, IFolderHelper folders)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        var general = Se.Language.General;
        var video = Se.Language.Video;
        Title = video.DvdCreatedTitle;
        Width = 540;
        MinWidth = 420;
        MaxHeight = 660;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Picker);

        var format = project.Pal ? "PAL   ·   720 × 576" : "NTSC   ·   720 × 480";
        var aspect = project.Wide ? "16:9" : "4:3";
        var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 18 };
        heading.Children.Add(MakeDisc());
        heading.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Spacing = 3,
            Children =
            {
                Label(Title, 21, true),
                Label(Path.GetFileName(project.Video), 14, true),
                Label($"{format}   ·   {aspect}   ·   MPEG-2", 12, muted: true),
            },
        }, 0, 1);

        var stats = new UniformGrid
        {
            Columns = 3,
            Children =
            {
                Metric(general.Duration, result.Duration.ToString(@"hh\:mm\:ss")),
                Metric(general.Chapters, result.Chapters.ToString()),
                Metric(general.Audio, result.AudioTracks == 0 ? "—" : $"{result.AudioTracks} × AC-3"),
            },
        };

        var fraction = (double)result.DiscBytes / project.Capacity;
        var disc = project.DualLayer ? "DVD-9" : "DVD-5";
        var usage = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Pair(Label($"{video.DvdDiscUsage}  ·  {disc}", 13, true),
                    Label($"{Bytes(result.DiscBytes)} / {Bytes(project.Capacity)}    {fraction:P1}", 13, true)),
                MakeUsageBar(fraction),
            },
        };

        var files = new StackPanel { Spacing = 7 };
        if (result.IsoBytes is long iso)
        {
            files.Children.Add(FileRow("fa-compact-disc", project.IsoFileName, iso, true));
        }

        if (project.Output == DvdOutput.Iso)
        {
            files.Children.Add(Label(video.DvdImageContents, 12, muted: true));
        }

        files.Children.Add(FileRow("fa-folder", "VIDEO_TS", result.TitleBytes, true));
        foreach (var file in result.TitleFiles)
        {
            var icon = Path.GetExtension(file.Name) switch
            {
                ".VOB" => "fa-film",
                ".BUP" => "fa-copy",
                _ => "fa-file-lines",
            };
            files.Children.Add(FileRow(icon, file.Name, file.Bytes, false));
        }

        var path = new SelectableTextBlock
        {
            Text = Path.GetFullPath(project.Folder), TextTrimming = TextTrimming.CharacterEllipsis,
            FontSize = UiUtil.ScaledFontSize(12), Foreground = EditorChrome.DimTextBrush,
        };
        ToolTip.SetTip(path, path.Text);
        var body = new StackPanel
        {
            Margin = new Thickness(24, 20), Spacing = 18,
            Children =
            {
                heading,
                new Border
                {
                    Background = EditorChrome.PanelBrush, BorderBrush = EditorChrome.LineBrush,
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(16, 13),
                    Child = new StackPanel
                    {
                        Spacing = 13,
                        Children = { stats, new Border { Background = EditorChrome.LineBrush, Height = 1 }, usage },
                    },
                },
                new StackPanel { Spacing = 3, Children = { Label(video.DvdFiles, 15, true), path } },
                files,
            },
        };

        var open = EditorChrome.MakeTextToolButton("fa-solid fa-folder-open", general.OpenOutputFolder,
            new AsyncRelayCommand(() => folders.OpenFolder(this, project.Folder)));
        var done = EditorChrome.AsPrimary(UiUtil.MakeButtonDone(new RelayCommand(Close)));
        done.IsDefault = true;
        Content = EditorChrome.MakeRoot(new ScrollViewer { Content = body }, EditorChrome.MakeButtonBar(open, done));
        UiUtil.FocusOnFirstActivation(this, done);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
    }

    // Match the decimal GB used for DVD-5 and DVD-9 capacity.
    private static string Bytes(long bytes) => bytes switch
    {
        >= 1_000_000_000 => $"{bytes / 1e9:0.##} GB",
        >= 1_000_000 => $"{bytes / 1e6:0.##} MB",
        >= 1_000 => $"{bytes / 1e3:0.##} KB",
        _ => $"{bytes} B",
    };

    private static TextBlock Label(string text, double size, bool bold = false, bool muted = false)
    {
        var label = new TextBlock
        {
            Text = text, FontSize = UiUtil.ScaledFontSize(size),
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
            Foreground = muted ? EditorChrome.DimTextBrush : EditorChrome.StrongTextBrush,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        if (text.Length > 30)
        {
            ToolTip.SetTip(label, text);
        }
        return label;
    }

    private static StackPanel Metric(string name, string value) => new()
    {
        Spacing = 3, Children = { Label(name, 12, muted: true), Label(value, 16, true) },
    };

    private static Border MakeUsageBar(double fraction)
    {
        var track = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(fraction, GridUnitType.Star)),
                new ColumnDefinition(new GridLength(1 - fraction, GridUnitType.Star)),
            },
            Children = { new Border { Background = EditorChrome.AccentFillBrush, CornerRadius = new CornerRadius(4) } },
        };
        return new Border
        {
            Height = 8, Background = EditorChrome.LineBrush, CornerRadius = new CornerRadius(4), Child = track,
        };
    }

    private static Grid Pair(Control left, Control right)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        grid.Children.Add(left);
        grid.Add(right, 0, 1);
        return grid;
    }

    private static Grid FileRow(string icon, string name, long size, bool topLevel)
    {
        var glyph = new ContentControl
        {
            Width = 18, VerticalAlignment = VerticalAlignment.Center,
            Foreground = topLevel || icon == "fa-film" ? EditorChrome.LinkBrush : EditorChrome.DimTextBrush,
        };
        Attached.SetIcon(glyph, "fa-solid " + icon);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        row.Children.Add(glyph);
        row.Add(Label(name, 13, topLevel), 0, 1);
        row.Add(Label(Bytes(size), 13, topLevel, !topLevel), 0, 2);
        row.Margin = new Thickness(topLevel ? 0 : 28, 0, 0, 0);
        return row;
    }

    private static Grid MakeDisc()
    {
        var sheen = new ConicGradientBrush();
        string[] colors = ["#6677BD", "#BBF1FF", "#F8FDFF", "#A2B0EE", "#8175BD", "#ECBFEF",
            "#FFF3D7", "#9FE7E9", "#6378B5", "#BDC8FF", "#F2F9FF", "#6677BD"];
        for (var i = 0; i < colors.Length; i++)
        {
            sheen.GradientStops.Add(new GradientStop(Color.Parse(colors[i]), (double)i / (colors.Length - 1)));
        }

        var disc = new Grid { Width = 80, Height = 80 };
        disc.Children.Add(new Ellipse { Fill = sheen });
        foreach (var diameter in new[] { 76, 70, 32, 27 })
        {
            disc.Children.Add(new Ellipse { Width = diameter, Height = diameter, Stroke = Brushes.White, StrokeThickness = 1, Opacity = 0.45 });
        }

        disc.Children.Add(new Ellipse { Width = 17, Height = 17, Fill = EditorChrome.WindowBrush, Stroke = Brushes.White, StrokeThickness = 1 });
        var check = new ContentControl
        {
            Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Attached.SetIcon(check, IconNames.Check);
        disc.Children.Add(new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Child = check,
            Background = Brush.Parse("#138452"), BorderBrush = EditorChrome.WindowBrush,
            BorderThickness = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
        });
        return disc;
    }
}
