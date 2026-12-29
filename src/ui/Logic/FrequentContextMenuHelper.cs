using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Nikse.SubtitleEdit.Logic.Config;
namespace Nikse.SubtitleEdit.Logic;
internal static class FrequentContextMenuHelper
{
    private const int MinClicksToHighlight = 2;
    private static readonly string StorePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Subtitle Edit", "frequent-context-menu.json");
    private static readonly Dictionary<string, int> UsageCounts = LoadCounts();
    private static readonly ConditionalWeakTable<MenuItem, string> OriginalHeaders = new();
    private static readonly ConditionalWeakTable<MenuItem, TextBlock> HighlightBlocks = new();
    private static readonly List<WeakReference<MenuItem>> TrackedItems = new();
    private static readonly HashSet<MenuItem> HookedPointerItems = new();
    private static readonly IBrush LightAccentBrush = new SolidColorBrush(Color.Parse("#B45309"));
    private static readonly IBrush DarkAccentBrush = new SolidColorBrush(Color.Parse("#F5C542"));
    [ModuleInitializer]
    internal static void Initialize()
    {
        MenuItem.ClickEvent.AddClassHandler<MenuItem>((item, _) => OnMenuItemClicked(item), RoutingStrategies.Direct | RoutingStrategies.Bubble, handledEventsToo: true);
        Control.LoadedEvent.AddClassHandler<MenuItem>((item, _) => { TrackItem(item); ApplyHighlight(item); }, RoutingStrategies.Direct | RoutingStrategies.Bubble, handledEventsToo: true);
        
    }
    internal static void ResetCounts()
    {
        UsageCounts.Clear();
        try { if (File.Exists(StorePath)) { File.Delete(StorePath); } } catch { }
        RefreshAllTrackedItems();
    }
    internal static void RefreshAllTrackedItems()
    {
        for (var i = TrackedItems.Count - 1; i >= 0; i--)
        {
            if (TrackedItems[i].TryGetTarget(out var item)) { ApplyHighlight(item); }
            else { TrackedItems.RemoveAt(i); }
        }
    }
    private static void TrackItem(MenuItem item)
    {
        if (item.Items.Count > 0) { return; }
        for (var i = TrackedItems.Count - 1; i >= 0; i--)
        {
            if (!TrackedItems[i].TryGetTarget(out var ex)) { TrackedItems.RemoveAt(i); }
            else if (ReferenceEquals(ex, item)) { return; }
        }
        TrackedItems.Add(new WeakReference<MenuItem>(item)); item.AttachedToVisualTree += (_, _) => ApplyHighlight(item);
    }
    private static void OnMenuItemClicked(MenuItem item)
    {
        if (!IsFeatureEnabled() || item.Items.Count > 0) { return; }
        TrackItem(item);
        var key = BuildScopedKey(item);
        if (key.Length == 0) { return; }
        UsageCounts[key] = UsageCounts.TryGetValue(key, out var c) ? c + 1 : 1;
        SaveCounts();
        ApplyHighlight(item);
    }
    private static void ApplyHighlight(MenuItem item)
    {
        if (item.Items.Count > 0) { return; }
        var raw = GetRawHeader(item);
        if (string.IsNullOrEmpty(raw)) { return; }
        var key = BuildScopedKey(item);
        var isTop = IsFeatureEnabled() && UsageCounts.TryGetValue(key, out var c) && c >= MinClicksToHighlight;
        if (isTop)
        {
            HookHoverEvents(item);
            var tb = new TextBlock { Text = "\u2605 " + raw.Replace("_", string.Empty), FontWeight = FontWeight.Bold, Foreground = GetAccentBrush() };
            HighlightBlocks.AddOrUpdate(item, tb);
            item.Header = tb;
        }
        else if (item.Header is TextBlock)
        {
            HighlightBlocks.Remove(item);
            item.Header = raw;
        }
    }
    private static void HookHoverEvents(MenuItem item)
    {
        if (!HookedPointerItems.Add(item)) { return; }
        item.PointerEntered += (_, _) => { if (HighlightBlocks.TryGetValue(item, out var tb)) { tb.ClearValue(TextBlock.ForegroundProperty); } };
        item.PointerExited += (_, _) => { if (HighlightBlocks.TryGetValue(item, out var tb)) { tb.Foreground = GetAccentBrush(); } };
    }
    private static bool IsFeatureEnabled() => Se.Settings.Appearance.HighlightFrequentMenuItems;
    private static IBrush GetAccentBrush() => Application.Current?.ActualThemeVariant == ThemeVariant.Dark ? DarkAccentBrush : LightAccentBrush;
    private static string GetMenuScope(MenuItem item)
    {
        if (item.Parent is MenuItem pm)
        {
            var lbl = !string.IsNullOrWhiteSpace(pm.Name) ? pm.Name.Trim() : GetRawHeader(pm)?.Replace("_", string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(lbl)) { return "sub:" + lbl; }
        }
        if (item.Parent is ContextMenu cm)
        {
            return "ctx:" + (cm.PlacementTarget?.GetType().Name ?? cm.Name ?? "ContextMenu");
        }
        if (item.Parent is StyledElement se) { return "menu:" + se.GetType().Name; }
        return "global";
    }
    private static string? GetRawHeader(MenuItem item)
    {
        if (OriginalHeaders.TryGetValue(item, out var saved)) { return saved; }
        if (item.Header is string text && !string.IsNullOrWhiteSpace(text))
        {
            OriginalHeaders.Add(item, text);
            return text;
        }
        if (item.Header is TextBlock tb && !string.IsNullOrWhiteSpace(tb.Text))
        {
            var cleaned = tb.Text.TrimStart('\u2605', ' ');
            OriginalHeaders.Add(item, cleaned);
            return cleaned;
        }
        return null;
    }
    private static string BuildScopedKey(MenuItem item)
    {
        var id = !string.IsNullOrWhiteSpace(item.Name) ? item.Name.Trim() : (GetRawHeader(item)?.Replace("_", string.Empty).Trim() ?? string.Empty);
        return id.Length == 0 ? string.Empty : GetMenuScope(item) + "::" + id;
    }
    private static Dictionary<string, int> LoadCounts()
    {
        try { if (File.Exists(StorePath)) { return JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(StorePath)) ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); } } catch { }
        return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    }
    private static void SaveCounts()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!); File.WriteAllText(StorePath, JsonSerializer.Serialize(UsageCounts, new JsonSerializerOptions { WriteIndented = true })); } catch { }
    }
}