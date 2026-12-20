using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Shared.Undocked;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

public static partial class InitLayout
{
    public const int WaveFormHeight = 150;
    public static int LayoutWithoutVideo = 15;

    public class LayoutPositions
    {
        public List<double> RowHeights { get; set; } = new();
        public List<double> ColumnWidths { get; set; } = new();
        public List<double> NestedRowHeights { get; set; } = new();
        public List<double> NestedColumnWidths { get; set; } = new();
        public double EditSectionHeight { get; set; }

        // store unit types so we do not convert Star/Auto to fixed pixels on restore
        public List<GridUnitType> RowUnitTypes { get; set; } = new();
        public List<GridUnitType> ColumnUnitTypes { get; set; } = new();
        public List<GridUnitType> NestedRowUnitTypes { get; set; } = new();
        public List<GridUnitType> NestedColumnUnitTypes { get; set; } = new();
    }

    private static double TrackHeight(RowDefinition row) => row.GetValue(InitWaveform.TracksProperty)?.VisibleHeight ?? 0;

    private static RowDefinition? FindEditRow(Grid contentGrid)
    {
        if (contentGrid.DataContext is not MainViewModel vm || vm.EditSectionRow is not { } row)
        {
            return null;
        }

        // Inline editing keeps the previous row for switching back, but it is no longer on screen.
        return vm.EditTextBox.ContentControl.GetLogicalAncestors().OfType<Grid>().Any(g => g.RowDefinitions.Contains(row)) ? row : null;
    }

    public static LayoutPositions SaveLayoutPositions(Grid? contentGrid)
    {
        if (contentGrid == null || contentGrid.Children.Count == 0)
        {
            return new LayoutPositions();
        }

        var positions = new LayoutPositions();

        // Save main grid row heights + unit types
        foreach (var rowDef in contentGrid.RowDefinitions)
        {
            positions.RowHeights.Add(rowDef.ActualHeight - TrackHeight(rowDef));
            positions.RowUnitTypes.Add(rowDef.Height.GridUnitType);
        }

        // Save main grid column widths + unit types
        foreach (var colDef in contentGrid.ColumnDefinitions)
        {
            positions.ColumnWidths.Add(colDef.ActualWidth);
            positions.ColumnUnitTypes.Add(colDef.Width.GridUnitType);
        }

        // Look for nested grids
        Grid? savedNestedGrid = null;
        foreach (var child in contentGrid.Children)
        {
            if (child is Border border && border.Child is Grid nestedGrid)
            {
                savedNestedGrid = nestedGrid;
                // Save nested grid row heights + unit types
                foreach (var rowDef in nestedGrid.RowDefinitions)
                {
                    positions.NestedRowHeights.Add(rowDef.ActualHeight - TrackHeight(rowDef));
                    positions.NestedRowUnitTypes.Add(rowDef.Height.GridUnitType);
                }

                // Save nested grid column widths + unit types
                foreach (var colDef in nestedGrid.ColumnDefinitions)
                {
                    positions.NestedColumnWidths.Add(colDef.ActualWidth);
                    positions.NestedColumnUnitTypes.Add(colDef.Width.GridUnitType);
                }

                break; // Only process the first nested grid found
            }
        }

        // In layouts such as 1 and 10 the edit splitter is deeper than the grids above.
        // Save only a user-set height, not the minimum measured from the labels (#17821).
        var editRow = FindEditRow(contentGrid);
        if (editRow != null && editRow.Height.IsAbsolute && editRow.Height.Value > editRow.MinHeight + 0.5 &&
            !contentGrid.RowDefinitions.Contains(editRow) && savedNestedGrid?.RowDefinitions.Contains(editRow) != true)
        {
            positions.EditSectionHeight = editRow.Height.Value;
        }

        return positions;
    }

    public static void RestoreLayoutPositions(LayoutPositions positions, Grid? contentGrid)
    {
        if (contentGrid == null ||
            contentGrid.Children.Count == 0 ||
            positions.ColumnWidths.Count + positions.RowHeights.Count == 0)
        {
            return;
        }

        // Restore main grid row heights - preserve Pixel, restore Star ratio, keep Auto
        for (var i = 0; i < Math.Min(contentGrid.RowDefinitions.Count, positions.RowHeights.Count); i++)
        {
            var savedHeight = positions.RowHeights[i];
            var unitType = i < positions.RowUnitTypes.Count ? positions.RowUnitTypes[i] : GridUnitType.Pixel; // default pixel
            if (savedHeight <= 0)
            {
                continue;
            }

            if (unitType == GridUnitType.Pixel)
            {
                contentGrid.RowDefinitions[i].Height = new GridLength(savedHeight + TrackHeight(contentGrid.RowDefinitions[i]), GridUnitType.Pixel);
            }
            else if (unitType == GridUnitType.Star)
            {
                contentGrid.RowDefinitions[i].Height = new GridLength(savedHeight, GridUnitType.Star);
            }
            // Auto: do nothing
        }

        // Restore main grid column widths - preserve Pixel, restore Star ratio, keep Auto
        for (var i = 0; i < Math.Min(contentGrid.ColumnDefinitions.Count, positions.ColumnWidths.Count); i++)
        {
            var savedWidth = positions.ColumnWidths[i];
            var unitType = i < positions.ColumnUnitTypes.Count ? positions.ColumnUnitTypes[i] : GridUnitType.Pixel;
            if (savedWidth <= 0)
            {
                continue;
            }

            if (unitType == GridUnitType.Pixel)
            {
                contentGrid.ColumnDefinitions[i].Width = new GridLength(savedWidth, GridUnitType.Pixel);
            }
            else if (unitType == GridUnitType.Star)
            {
                contentGrid.ColumnDefinitions[i].Width = new GridLength(savedWidth, GridUnitType.Star);
            }
            // Auto: do nothing
        }

        // Look for nested grids to restore
        foreach (var child in contentGrid.Children)
        {
            if (child is Border border && border.Child is Grid nestedGrid)
            {
                // Restore nested grid row heights - preserve Pixel, restore Star ratio, keep Auto
                for (var i = 0; i < Math.Min(nestedGrid.RowDefinitions.Count, positions.NestedRowHeights.Count); i++)
                {
                    var savedHeight = positions.NestedRowHeights[i];
                    var unitType = i < positions.NestedRowUnitTypes.Count ? positions.NestedRowUnitTypes[i] : GridUnitType.Pixel;
                    if (savedHeight <= 0)
                    {
                        continue;
                    }

                    if (unitType == GridUnitType.Pixel)
                    {
                        nestedGrid.RowDefinitions[i].Height = new GridLength(savedHeight + TrackHeight(nestedGrid.RowDefinitions[i]), GridUnitType.Pixel);
                    }
                    else if (unitType == GridUnitType.Star)
                    {
                        nestedGrid.RowDefinitions[i].Height = new GridLength(savedHeight, GridUnitType.Star);
                    }
                    // Auto: do nothing
                }

                // Restore nested grid column widths (video/list view splitter) - preserve Pixel, restore Star ratio, keep Auto
                for (var i = 0; i < Math.Min(nestedGrid.ColumnDefinitions.Count, positions.NestedColumnWidths.Count); i++)
                {
                    var savedWidth = positions.NestedColumnWidths[i];
                    var unitType = i < positions.NestedColumnUnitTypes.Count ? positions.NestedColumnUnitTypes[i] : GridUnitType.Pixel;
                    if (savedWidth <= 0)
                    {
                        continue;
                    }

                    if (unitType == GridUnitType.Pixel)
                    {
                        nestedGrid.ColumnDefinitions[i].Width = new GridLength(savedWidth, GridUnitType.Pixel);
                    }
                    else if (unitType == GridUnitType.Star)
                    {
                        nestedGrid.ColumnDefinitions[i].Width = new GridLength(savedWidth, GridUnitType.Star);
                    }
                    // Auto: do nothing (usually the splitter column)
                }

                break; // Only process the first nested grid found
            }
        }

        var editRow = FindEditRow(contentGrid);
        if (editRow != null && editRow.Height.IsAbsolute &&
            positions.EditSectionHeight > editRow.MinHeight && double.IsFinite(positions.EditSectionHeight))
        {
            editRow.Height = new GridLength(positions.EditSectionHeight);
        }
    }

    public static int MakeLayout(MainView mainPage, MainViewModel vm, int layoutNumber)
    {
        return layoutNumber switch
        {
            2 => MakeLayout2(mainPage, vm),
            3 => MakeLayout3(mainPage, vm),
            4 => MakeLayout4(mainPage, vm),
            5 => MakeLayout5(mainPage, vm),
            6 => MakeLayout6(mainPage, vm),
            7 => MakeLayout7(mainPage, vm),
            8 => MakeLayout8(mainPage, vm),
            9 => MakeLayout9(mainPage, vm),
            10 => MakeLayout10(mainPage, vm),
            11 => MakeLayout11(mainPage, vm),
            12 => MakeLayout12(mainPage, vm),
            13 => MakeLayout13(mainPage, vm),
            14 => MakeLayout14(mainPage, vm),
            15 => MakeLayout15(mainPage, vm),
            _ => MakeLayout1(mainPage, vm)
        };
    }

    private static int MakeLayout1(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };

        // Top content (will hold the nested grid)
        var topContent = new Border();
        Grid.SetRow(topContent, 0);
        contentGrid.Children.Add(topContent);

        // Create a nested grid with columns (for vertical split)
        var nestedGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star)
            }
        };

        // Left part of nested grid
        var nestedLeft = new Border
        {
            Child = MakeListViewAndEditBox(mainPage, vm)
        };
        Grid.SetColumn(nestedLeft, 0);
        nestedGrid.Children.Add(nestedLeft);

        // Vertical GridSplitter
        var nestedSplitter = new GridSplitter
        {
            Width = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(nestedSplitter, 1);
        nestedGrid.Children.Add(nestedSplitter);

        // Right part of nested grid
        var nestedRight = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
        };
        Grid.SetColumn(nestedRight, 2);
        nestedGrid.Children.Add(nestedRight);

        // Add nested grid to top content
        topContent.Child = nestedGrid;

        // Main GridSplitter (horizontal)
        var splitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(splitter, 1);
        contentGrid.Children.Add(splitter);

        // Bottom content
        var bottomContent = new Border
        {
            Child = InitWaveform.MakeWaveform(vm),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN,
        };
        Grid.SetRow(bottomContent, 2);
        contentGrid.Children.Add(bottomContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        // set waveform height
        contentGrid.RowDefinitions[2].Height = new GridLength(WaveFormHeight, GridUnitType.Pixel);

        return 1;
    }

    private static int MakeLayout2(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };

        // Top content (will hold the nested grid)
        var topContent = new Border();
        Grid.SetRow(topContent, 0);
        contentGrid.Children.Add(topContent);

        // Create a nested grid with columns (for vertical split)
        var nestedGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star)
            }
        };

        // Left part of nested grid
        var nestedLeft = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
        };
        Grid.SetColumn(nestedLeft, 0);
        nestedGrid.Children.Add(nestedLeft);

        // Vertical GridSplitter
        var nestedSplitter = new GridSplitter
        {
            Width = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(nestedSplitter, 1);
        nestedGrid.Children.Add(nestedSplitter);

        // Right part of nested grid
        var nestedRight = new Border
        {
            Child = MakeListViewAndEditBox(mainPage, vm)
        };
        Grid.SetColumn(nestedRight, 2);
        nestedGrid.Children.Add(nestedRight);

        // Add nested grid to top content
        topContent.Child = nestedGrid;

        // Main GridSplitter (horizontal)
        var splitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(splitter, 1);
        contentGrid.Children.Add(splitter);

        // Bottom content
        var bottomContent = new Border
        {
            Child = InitWaveform.MakeWaveform(vm),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN,
        };
        Grid.SetRow(bottomContent, 2);
        contentGrid.Children.Add(bottomContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        // set waveform height
        contentGrid.RowDefinitions[2].Height = new GridLength(WaveFormHeight, GridUnitType.Pixel);

        return 2;
    }

    private static int MakeLayout3(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star)
            }
        };

        // Left content (will hold the nested grid)
        var leftContent = new Border();
        Grid.SetColumn(leftContent, 0);
        contentGrid.Children.Add(leftContent);

        // Create a nested grid with rows (for horizontal split in left section)
        var nestedGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(WaveFormHeight, GridUnitType.Pixel)
            }
        };

        // Top part of nested grid
        var nestedTop = new Border
        {
            Child = MakeListViewAndEditBox(mainPage, vm)
        };
        Grid.SetRow(nestedTop, 0);
        nestedGrid.Children.Add(nestedTop);

        // Horizontal GridSplitter in left section
        var nestedSplitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(nestedSplitter, 1);
        nestedGrid.Children.Add(nestedSplitter);

        // Bottom part of nested grid
        var nestedBottom = new Border
        {
            Child = InitWaveform.MakeWaveform(vm),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN,
        };
        Grid.SetRow(nestedBottom, 2);
        nestedGrid.Children.Add(nestedBottom);

        // Add nested grid to left content
        leftContent.Child = nestedGrid;

        // Main GridSplitter (vertical)
        var splitter = new GridSplitter
        {
            Width = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(splitter, 1);
        contentGrid.Children.Add(splitter);

        // Right content
        var rightContent = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
        };
        Grid.SetColumn(rightContent, 2);
        contentGrid.Children.Add(rightContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        return 3;
    }

    private static int MakeLayout4(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star)
            }
        };

        // Left content (single panel, no splitter)
        var leftContent = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
        };
        Grid.SetColumn(leftContent, 0);
        contentGrid.Children.Add(leftContent);

        // Main GridSplitter (vertical between left and right sections)
        var mainSplitter = new GridSplitter
        {
            Width = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(mainSplitter, 1);
        contentGrid.Children.Add(mainSplitter);

        // Right content (will hold the nested grid for right section)
        var rightContent = new Border();
        Grid.SetColumn(rightContent, 2);
        contentGrid.Children.Add(rightContent);

        // Create a nested grid with rows for right section (horizontal split)
        var rightNestedGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(WaveFormHeight, GridUnitType.Pixel),
            }
        };

        // Top part of right nested grid
        var rightNestedTop = new Border
        {
            Child = MakeListViewAndEditBox(mainPage, vm)
        };
        Grid.SetRow(rightNestedTop, 0);
        rightNestedGrid.Children.Add(rightNestedTop);

        // Horizontal GridSplitter in right section
        var rightNestedSplitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(rightNestedSplitter, 1);
        rightNestedGrid.Children.Add(rightNestedSplitter);

        // Bottom part of right nested grid
        var rightNestedBottom = new Border
        {
            Child = InitWaveform.MakeWaveform(vm),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN,
        };
        Grid.SetRow(rightNestedBottom, 2);
        rightNestedGrid.Children.Add(rightNestedBottom);

        // Add right nested grid to right content
        rightContent.Child = rightNestedGrid;

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        return 4;
    }

    private static int MakeLayout5(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };

        // Top section
        var topContent = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
        };
        Grid.SetRow(topContent, 0);
        contentGrid.Children.Add(topContent);

        // First horizontal splitter (between top and middle)
        var firstSplitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(firstSplitter, 1);
        contentGrid.Children.Add(firstSplitter);

        // Middle section
        var middleContent = new Border
        {
            Child = MakeListViewAndEditBox(mainPage, vm)
        };
        Grid.SetRow(middleContent, 2);
        contentGrid.Children.Add(middleContent);

        // Second horizontal splitter (between middle and bottom)
        var secondSplitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(secondSplitter, 3);
        contentGrid.Children.Add(secondSplitter);

        // Bottom section
        var bottomContent = new Border
        {
            Child = InitWaveform.MakeWaveform(vm),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN,
        };
        Grid.SetRow(bottomContent, 4);
        contentGrid.Children.Add(bottomContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        return 5;
    }

    private static int MakeLayout6(MainView mainPage, MainViewModel vm)
    {

        var contentGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(WaveFormHeight, GridUnitType.Pixel),
            }
        };

        // video player
        var borderVideo = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
            Width = 0, 
            Height = 0,  
            ZIndex = -1000,
        };
        Grid.SetRow(borderVideo, 0);
        contentGrid.Children.Add(borderVideo);

        // Top section
        var topContent = new Border
        {
            Child = MakeListViewAndEditBox(mainPage, vm)
        };
        Grid.SetRow(topContent, 0);
        contentGrid.Children.Add(topContent);

        // Horizontal splitter
        var splitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(splitter, 1);
        contentGrid.Children.Add(splitter);

        // Bottom section
        var bottomContent = new Border
        {
            Child = InitWaveform.MakeWaveform(vm),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN,
        };
        Grid.SetRow(bottomContent, 2);
        contentGrid.Children.Add(bottomContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        return 6;
    }

    private static int MakeLayout7(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star)
            }
        };

        // Left section
        var leftContent = new Border
        {
            Child = MakeListViewAndEditBox(mainPage, vm)
        };
        Grid.SetColumn(leftContent, 0);
        contentGrid.Children.Add(leftContent);

        // Vertical splitter
        var splitter = new GridSplitter
        {
            Width = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(splitter, 1);
        contentGrid.Children.Add(splitter);

        // Right section
        var rightContent = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
        };
        Grid.SetColumn(rightContent, 2);
        contentGrid.Children.Add(rightContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        return 7;
    }

    private static int MakeLayout8(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };

        // Top section
        var topContent = new Border
        {
            Child = MakeListViewAndEditBox(mainPage, vm)
        };
        Grid.SetRow(topContent, 0);
        contentGrid.Children.Add(topContent);

        // Horizontal splitter
        var splitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(splitter, 1);
        contentGrid.Children.Add(splitter);

        // Bottom section
        var bottomContent = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
        };
        Grid.SetRow(bottomContent, 2);
        contentGrid.Children.Add(bottomContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        return 8;
    }

    private static int MakeLayout9(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };

        // Top section
        var topContent = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
        };
        Grid.SetRow(topContent, 0);
        contentGrid.Children.Add(topContent);

        // Horizontal splitter
        var splitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(splitter, 1);
        contentGrid.Children.Add(splitter);

        // Bottom section
        var bottomContent = new Border
        {
            Child = MakeListViewAndEditBox(mainPage, vm)
        };
        Grid.SetRow(bottomContent, 2);
        contentGrid.Children.Add(bottomContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        return 9;
    }

    private static int MakeLayout10(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };

        // Top content (will hold the nested grid)
        var topContent = new Border();
        Grid.SetRow(topContent, 0);
        contentGrid.Children.Add(topContent);

        // Create a nested grid with columns (for vertical split)
        var nestedGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star)
            }
        };

        // Left part of nested grid
        var nestedLeft = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
        };
        Grid.SetColumn(nestedLeft, 0);
        nestedGrid.Children.Add(nestedLeft);

        // Vertical GridSplitter
        var nestedSplitter = new GridSplitter
        {
            Width = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(nestedSplitter, 1);
        nestedGrid.Children.Add(nestedSplitter);

        // The subtitle grid goes at the bottom on its own; the edit box is detached so it can
        // sit under the waveform, matching the layout thumbnail and SE4's Aegisub-style
        // layout (issue #13940).
        var listViewOnly = InitListViewAndEditBox.MakeLayoutListViewAndEditBox(mainPage, vm, detachedEditBox: true, out var editSection);

        // Right part of nested grid: waveform on top, edit box below
        var rightGrid = new Grid
        {
            RowDefinitions =
            {
                // The floor keeps the edit box splitter from dragging the waveform away to
                // nothing, leaving no handle to drag back (same reason as the grid's floor).
                new RowDefinition(GridLength.Star) { MinHeight = 45 },
                // Sized by AttachDetachedEditBoxSplitter below (fixed Pixel row, #14834).
                new RowDefinition(GridLength.Auto),
            }
        };

        var waveformBorder = new Border
        {
            Child = InitWaveform.MakeWaveform(vm),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN,
        };
        Grid.SetRow(waveformBorder, 0);
        rightGrid.Children.Add(waveformBorder);

        Grid.SetRow(editSection, 1);
        rightGrid.Children.Add(editSection);
        InitListViewAndEditBox.AttachDetachedEditBoxSplitter(vm, rightGrid, editSection);

        var nestedRight = new Border
        {
            Child = rightGrid,
        };
        Grid.SetColumn(nestedRight, 2);
        nestedGrid.Children.Add(nestedRight);

        // Add nested grid to top content
        topContent.Child = nestedGrid;

        // Main GridSplitter (horizontal)
        var splitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(splitter, 1);
        contentGrid.Children.Add(splitter);

        // Bottom content
        var bottomContent = new Border
        {
            Child = WithErrorsAndBookmarksPanel(listViewOnly, vm)
        };
        Grid.SetRow(bottomContent, 2);
        contentGrid.Children.Add(bottomContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        return 10;
    }

    private static int MakeLayout11(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };

        // Top section
        var topContent = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
        };
        Grid.SetRow(topContent, 0);
        contentGrid.Children.Add(topContent);

        // First horizontal splitter (between top and middle)
        var firstSplitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(firstSplitter, 1);
        contentGrid.Children.Add(firstSplitter);

        // Middle section
        var middleContent = new Border
        {
            Child = InitWaveform.MakeWaveform(vm),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN,
        };
        Grid.SetRow(middleContent, 2);
        contentGrid.Children.Add(middleContent);

        // Second horizontal splitter (between middle and bottom)
        var secondSplitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(secondSplitter, 3);
        contentGrid.Children.Add(secondSplitter);

        // Bottom section
        var bottomContent = new Border
        {
            Child = MakeListViewAndEditBox(mainPage, vm)
        };
        Grid.SetRow(bottomContent, 4);
        contentGrid.Children.Add(bottomContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        return 11;
    }

    private static int MakeLayout12(MainView mainPage, MainViewModel vm)
    {
        // Layout 1 with the text box moved under the video player (issue #14812).
        return MakeLayoutTextBoxBelowVideo(mainPage, vm, videoOnLeft: false);
    }

    private static int MakeLayout13(MainView mainPage, MainViewModel vm)
    {
        // Layout 2 with the text box moved under the video player (issue #14812).
        return MakeLayoutTextBoxBelowVideo(mainPage, vm, videoOnLeft: true);
    }

    /// <summary>
    /// Layouts 12 and 13: the subtitle grid on its own in one column, the video player with the
    /// edit box directly below it in the other column, and the waveform across the bottom.
    /// </summary>
    private static int MakeLayoutTextBoxBelowVideo(MainView mainPage, MainViewModel vm, bool videoOnLeft)
    {
        var contentGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };

        // Top content (will hold the nested grid)
        var topContent = new Border();
        Grid.SetRow(topContent, 0);
        contentGrid.Children.Add(topContent);

        // Create a nested grid with columns (for vertical split)
        var nestedGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star)
            }
        };

        // The edit box is detached from the grid so it can sit under the video player.
        var listViewOnly = InitListViewAndEditBox.MakeLayoutListViewAndEditBox(mainPage, vm, detachedEditBox: true, out var editSection);

        // Video on top, edit box below
        var videoGrid = new Grid
        {
            RowDefinitions =
            {
                // The floor keeps the edit box splitter from dragging the video away to
                // nothing, leaving no handle to drag back (same reason as the grid's floor).
                new RowDefinition(GridLength.Star) { MinHeight = 45 },
                // Sized by AttachDetachedEditBoxSplitter below (fixed Pixel row, #14834).
                new RowDefinition(GridLength.Auto),
            }
        };

        var videoBorder = new Border
        {
            Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm),
        };
        Grid.SetRow(videoBorder, 0);
        videoGrid.Children.Add(videoBorder);

        Grid.SetRow(editSection, 1);
        videoGrid.Children.Add(editSection);
        InitListViewAndEditBox.AttachDetachedEditBoxSplitter(vm, videoGrid, editSection);

        var gridBorder = new Border
        {
            Child = WithErrorsAndBookmarksPanel(listViewOnly, vm),
        };
        Grid.SetColumn(gridBorder, videoOnLeft ? 2 : 0);
        nestedGrid.Children.Add(gridBorder);

        // Vertical GridSplitter
        var nestedSplitter = new GridSplitter
        {
            Width = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(nestedSplitter, 1);
        nestedGrid.Children.Add(nestedSplitter);

        var videoAndEditBorder = new Border
        {
            Child = videoGrid,
        };
        Grid.SetColumn(videoAndEditBorder, videoOnLeft ? 0 : 2);
        nestedGrid.Children.Add(videoAndEditBorder);

        // Add nested grid to top content
        topContent.Child = nestedGrid;

        // Main GridSplitter (horizontal)
        var splitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(splitter, 1);
        contentGrid.Children.Add(splitter);

        // Bottom content
        var bottomContent = new Border
        {
            Child = InitWaveform.MakeWaveform(vm),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN,
        };
        Grid.SetRow(bottomContent, 2);
        contentGrid.Children.Add(bottomContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        // set waveform height
        contentGrid.RowDefinitions[2].Height = new GridLength(WaveFormHeight, GridUnitType.Pixel);

        return videoOnLeft ? 13 : 12;
    }

    /// <summary>
    /// Layout 14, the dubbing layout: the script view (every line with its voicing status, speaker
    /// and play/re-voice buttons) on the left, the video player above the subtitle grid and edit
    /// box on the right, and the waveform across the bottom.
    /// </summary>
    private static int MakeLayout14(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            }
        };

        var topContent = new Border();
        Grid.SetRow(topContent, 0);
        contentGrid.Children.Add(topContent);

        var nestedGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(1.2, GridUnitType.Star) { MinWidth = 220 },
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star)
            }
        };

        var nestedLeft = new Border { Child = Dubbing.DubbingPanel.Make(vm) };
        Grid.SetColumn(nestedLeft, 0);
        nestedGrid.Children.Add(nestedLeft);

        nestedGrid.Add(new GridSplitter
        {
            Width = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        }, 0, 1);

        // Right: the video, and under it the grid and edit box for changing a line's text or timing.
        var rightGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star) { MinHeight = 45 },
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star) { MinHeight = 45 },
            }
        };
        rightGrid.Add(new Border { Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm) }, 0, 0);
        rightGrid.Add(new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        }, 1, 0);
        rightGrid.Add(new Border { Child = MakeListViewAndEditBox(mainPage, vm) }, 2, 0);

        var nestedRight = new Border { Child = rightGrid };
        Grid.SetColumn(nestedRight, 2);
        nestedGrid.Children.Add(nestedRight);

        topContent.Child = nestedGrid;

        var splitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(splitter, 1);
        contentGrid.Children.Add(splitter);

        var bottomContent = new Border
        {
            Child = InitWaveform.MakeWaveform(vm),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN,
        };
        Grid.SetRow(bottomContent, 2);
        contentGrid.Children.Add(bottomContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);

        contentGrid.RowDefinitions[2].Height = new GridLength(WaveFormHeight, GridUnitType.Pixel);

        return 14;
    }

    /// <summary>
    /// The subtitle grid with the edit box, with the errors and bookmarks panel on its left when
    /// that is switched on in Settings - Appearance.
    /// </summary>
    private static Control MakeListViewAndEditBox(MainView mainPage, MainViewModel vm)
    {
        var listViewAndEditBox = InitListViewAndEditBox.MakeLayoutListViewAndEditBox(mainPage, vm);
        if (Se.Settings.Appearance.ShowErrorsAndBookmarksPanel)
        {
            // The override tag chips came with the panel in the old quality control layout.
            AddAssaTagChips(listViewAndEditBox, vm);
        }

        return WithErrorsAndBookmarksPanel(listViewAndEditBox, vm);
    }

    private static Control WithErrorsAndBookmarksPanel(Control listViewAndEditBox, MainViewModel vm)
    {
        return Se.Settings.Appearance.ShowErrorsAndBookmarksPanel
            ? MakeErrorsAndBookmarksPanelGrid(listViewAndEditBox, vm)
            : listViewAndEditBox;
    }

    /// <summary>
    /// The QC panel (errors with Fix buttons, bookmarks, play/speak bar) beside the given
    /// grid. It sits in a grid of its own, so the saved splitter positions of the outer grids keep
    /// their meaning.
    /// </summary>
    private static Grid MakeErrorsAndBookmarksPanelGrid(Control listViewAndEditBox, MainViewModel vm)
    {
        var qcGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(300, GridUnitType.Pixel)) { MinWidth = 160 },
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
            }
        };
        qcGrid.Add(QcLayoutPanel.Make(vm), 0, 0);
        qcGrid.Add(new GridSplitter
        {
            Width = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        }, 0, 1);
        qcGrid.Add(listViewAndEditBox, 0, 2);
        return qcGrid;
    }

    /// <summary>
    /// Puts the override tag chips above the "Text" label of the text box.
    /// </summary>
    private static void AddAssaTagChips(Grid editArea, MainViewModel vm)
    {
        var textEditGrid = editArea.GetLogicalDescendants()
            .OfType<Grid>()
            .FirstOrDefault(p => p.Name == "SubtitleTextEditGrid");
        if (textEditGrid == null)
        {
            return;
        }

        // The chips get a row of their own above the "Text" label, across the whole text area:
        // next to the label they shared the row with the chars/sec label and had no room to wrap.
        // The row is Auto, so it takes no space while there is nothing to show.
        textEditGrid.RowDefinitions.Insert(0, new RowDefinition(GridLength.Auto));
        foreach (var child in textEditGrid.Children)
        {
            Grid.SetRow(child, Grid.GetRow(child) + 1);
        }

        var chips = AssaTagChips.Make(vm);
        chips.Margin = new Thickness(0, 0, 0, 3);
        Grid.SetRow(chips, 0);
        Grid.SetColumnSpan(chips, Math.Max(1, textEditGrid.ColumnDefinitions.Count));
        textEditGrid.Children.Add(chips);
    }

    private static int MakeLayout15(MainView mainPage, MainViewModel vm)
    {
        // Detach the live video player from the old layout BEFORE cleaning it up. Otherwise
        // CleanupOldContent walks into it and sets Content = null / clears its inner grid, which
        // tears down the native mpv/VLC render host on the UI thread while the file is still open -
        // freezing the UI. Layouts 1-14 avoid this by recreating the player via MakeLayoutVideoPlayer
        // (which CloseFile()s the old one first); layout 15 reuses the live control, so it must be
        // pulled out of the tree first.
        vm.VideoPlayerControl?.RemoveControlFromParent();

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(MakeListViewAndEditBox(mainPage, vm));

        // keep the video player alive but hidden so switching back to a video layout is instant
        if (vm.VideoPlayerControl != null)
        {
            vm.ContentGrid.Children.Add(vm.VideoPlayerControl);
            vm.VideoPlayerControl.IsVisible = false;
        }

        return 15;
    }

    internal static void MakeLayoutWithoutVideoKeepVideo(MainView mainPage, MainViewModel vm)
    {
        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(MakeListViewAndEditBox(mainPage, vm));
    }

    /// <summary>
    /// The main window's layout while video and/or waveform are undocked (#17218): with both
    /// undocked only the list and edit box are left; with only the video undocked the waveform
    /// stays docked below the list; with only the waveform undocked the video stays to the right.
    /// </summary>
    internal static void MakeLayoutForUndockMode(MainView mainPage, MainViewModel vm, UndockMode mode)
    {
        switch (mode)
        {
            case UndockMode.VideoOnly:
                MakeLayoutWaveformBelowList(mainPage, vm);
                break;
            case UndockMode.WaveformOnly:
                MakeLayoutVideoRightOfList(mainPage, vm);
                break;
            default:
                MakeLayoutWithoutVideoKeepVideo(mainPage, vm);
                break;
        }
    }

    private static void MakeLayoutWaveformBelowList(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star),
            }
        };

        var topContent = new Border { Child = MakeListViewAndEditBox(mainPage, vm) };
        Grid.SetRow(topContent, 0);
        contentGrid.Children.Add(topContent);

        var splitter = new GridSplitter
        {
            Height = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(splitter, 1);
        contentGrid.Children.Add(splitter);

        var bottomContent = new Border
        {
            Child = InitWaveform.MakeWaveform(vm),
            VerticalAlignment = VerticalAlignment.Stretch,
            Height = double.NaN,
        };
        Grid.SetRow(bottomContent, 2);
        contentGrid.Children.Add(bottomContent);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);
        contentGrid.RowDefinitions[2].Height = new GridLength(WaveFormHeight, GridUnitType.Pixel);
    }

    private static void MakeLayoutVideoRightOfList(MainView mainPage, MainViewModel vm)
    {
        var contentGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
            }
        };

        var left = new Border { Child = MakeListViewAndEditBox(mainPage, vm) };
        Grid.SetColumn(left, 0);
        contentGrid.Children.Add(left);

        var splitter = new GridSplitter
        {
            Width = UiUtil.SplitterWidthOrHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(splitter, 1);
        contentGrid.Children.Add(splitter);

        // Carries the open video and its position over from the docked player it replaces.
        var right = new Border { Child = InitVideoPlayer.MakeLayoutVideoPlayer(vm) };
        Grid.SetColumn(right, 2);
        contentGrid.Children.Add(right);

        CleanupOldContent(vm.ContentGrid);
        vm.ContentGrid.Children.Add(contentGrid);
    }

    internal static bool LayoutHasNoVideo(int layoutNumber)
    {
        return layoutNumber == LayoutWithoutVideo;
    }

    private static void CleanupOldContent(Grid contentGrid)
    {
        // Recursively dispose controls and unhook events
        foreach (var child in contentGrid.Children)
        {
            CleanupControl(child);
        }

        contentGrid.Children.Clear();
    }

    private static void CleanupControl(Control? control)
    {
        if (control == null)
        {
            return;
        }

        // Handle AudioVisualizer - clear specific references
        if (control is AudioVisualizer audioVisualizer)
        {
            audioVisualizer.MenuFlyout = new MenuFlyout();
        }
        // Handle TableView (the main subtitle grid) - clear data bindings and sources
        else if (control is TableView tableView)
        {
            tableView.ItemsSource = null;
            tableView.SelectedItem = null;
            tableView.Columns.Clear();
            tableView.ContextFlyout = null;
        }
        // Handle TextBox - clear event handlers
        else if (control is TextBox textBox)
        {
            textBox.TextChanged -= null;
            textBox.GotFocus -= null;
            textBox.PointerReleased -= null;
        }
        // Handle Panels (Grid, StackPanel, etc.)
        else if (control is Panel panel)
        {
            foreach (var child in panel.Children)
            {
                CleanupControl(child);
            }
            panel.Children.Clear();
        }
        // Handle Borders
        else if (control is Border border)
        {
            CleanupControl(border.Child);
            border.Child = null;
        }
        // Handle ContentControl (Button, etc.)
        else if (control is ContentControl contentControl)
        {
            if (contentControl.Content is Control childControl)
            {
                CleanupControl(childControl);
            }
            contentControl.Content = null;
        }

        // Dispose if the control implements IDisposable
        if (control is IDisposable disposable)
        {
            try
            {
                disposable.Dispose();
            }
            catch
            {
                // Ignore disposal errors
            }
        }
    }
}