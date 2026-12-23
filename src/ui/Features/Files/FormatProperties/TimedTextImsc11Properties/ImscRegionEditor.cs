using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace Nikse.SubtitleEdit.Features.Files.FormatProperties.TimedTextImsc11Properties;

public partial class ImscRegionEditor : ObservableObject
{
    private static readonly XNamespace Tt = "http://www.w3.org/ns/ttml";
    private static readonly XNamespace Tts = "http://www.w3.org/ns/ttml#styling";
    private readonly Dictionary<string, SeImscRegion> _original = new();
    private readonly TimedTextImsc11PropertiesViewModel _owner;

    public ObservableCollection<string> RegionIds { get; } = [];
    public ObservableCollection<SeImscRegion> Regions { get; } = [];
    public ObservableCollection<SeImscRegionPreset> Presets { get; } = [];
    [ObservableProperty] private SeImscRegion? _selected;
    [ObservableProperty] private SeImscRegionPreset? _preset;
    [ObservableProperty] private string _name = string.Empty;

    public ImscRegionEditor(TimedTextImsc11PropertiesViewModel owner)
    {
        _owner = owner;
    }

    private static bool Pair(string? value, out decimal x, out decimal y)
    {
        x = y = 0;
        var parts = value?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return parts is [var a, var b] && a.EndsWith('%') && b.EndsWith('%') &&
               decimal.TryParse(a[..^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out x) &&
               decimal.TryParse(b[..^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out y);
    }

    private static string Id(XElement region) => (string?)region.Attribute(XNamespace.Xml + "id") ?? (string?)region.Attribute("id") ?? "";

    public void Load(XElement root)
    {
        foreach (var node in root.Descendants(Tt + "region"))
        {
            var id = Id(node);
            if (id.Length == 0 || !Pair((string?)node.Attribute(Tts + "origin"), out var x, out var y) ||
                !Pair((string?)node.Attribute(Tts + "extent"), out var w, out var h))
            {
                continue;
            }

            var region = new SeImscRegion(id, x, y, w, h, (string?)node.Attribute(Tts + "displayAlign") ?? "",
                (string?)node.Attribute(Tts + "textAlign") ?? "");
            if (region.FitsFrame && _original.TryAdd(id, region))
            {
                Regions.Add(region);
                RegionIds.Add(region.Id);
            }
        }

        Selected = Regions.FirstOrDefault(r => r.Id == _owner.SelectedDefaultRegion)
                   ?? Regions.FirstOrDefault(r => r.Id == "region.bottomCenter") ?? Regions.FirstOrDefault();
        foreach (var preset in Se.Settings.Formats.TimedTextImsc11Presets)
        {
            Presets.Add(preset);
        }
    }

    public void Update(SeImscRegion value)
    {
        var index = Regions.IndexOf(Selected!);
        if (index >= 0)
        {
            Regions[index] = value;
            Selected = value;
        }
    }

    partial void OnPresetChanged(SeImscRegionPreset? value)
    {
        if (value != null)
        {
            Name = value.Name;
        }
    }

    [RelayCommand]
    private void SavePreset()
    {
        var name = Name.Trim();
        if (name.Length == 0 || Regions.Count == 0 || Regions.Any(r => !r.FitsFrame))
        {
            return;
        }

        var old = Presets.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var preset = new SeImscRegionPreset(name, _owner.SelectedDefaultRegion, Regions.ToList());
        if (old != null)
        {
            Presets.Remove(old);
        }

        Presets.Add(preset);
        Preset = preset;
    }

    [RelayCommand]
    private void DeletePreset()
    {
        if (Preset != null)
        {
            var deleted = Preset;
            Preset = null;
            Presets.Remove(deleted);
            Name = string.Empty;
        }
    }

    [RelayCommand]
    private void ApplyPreset()
    {
        if (Preset is not { } preset || Regions.Any(r => !r.FitsFrame))
        {
            return;
        }

        foreach (var region in preset.Regions.Where(r => r.FitsFrame))
        {
            var existing = Regions.FirstOrDefault(r => r.Id == region.Id);
            if (existing != null)
            {
                Regions[Regions.IndexOf(existing)] = region;
            }
            else if (!_owner.DefaultRegions.Contains(region.Id))
            {
                Regions.Add(region);
                RegionIds.Add(region.Id);
                _owner.DefaultRegions.Add(region.Id);
            }
        }

        if (_owner.DefaultRegions.Contains(preset.DefaultRegion))
        {
            _owner.SelectedDefaultRegion = preset.DefaultRegion;
        }

        Selected = Regions.FirstOrDefault(r => r.Id == preset.DefaultRegion) ?? Regions.FirstOrDefault(r => r.Id == "region.bottomCenter") ?? Regions.FirstOrDefault();
    }

    public void Write(XElement root)
    {
        foreach (var region in Regions)
        {
            _original.TryGetValue(region.Id, out var original);
            if (region == original)
            {
                continue;
            }

            var node = root.Descendants(Tt + "region").FirstOrDefault(n => Id(n) == region.Id);
            if (node == null)
            {
                var layout = root.Descendants(Tt + "layout").FirstOrDefault();
                if (layout == null)
                {
                    layout = new XElement(Tt + "layout");
                    var head = root.Element(Tt + "head");
                    if (head == null)
                    {
                        head = new XElement(Tt + "head");
                        root.AddFirst(head);
                    }
                    head.Add(layout);
                }
                node = new XElement(Tt + "region", new XAttribute(XNamespace.Xml + "id", region.Id));
                layout.Add(node);
            }

            if (original?.X != region.X || original.Y != region.Y)
            {
                node.SetAttributeValue(Tts + "origin", FormattableString.Invariant($"{region.X}% {region.Y}%"));
            }
            if (original?.Width != region.Width || original.Height != region.Height)
            {
                node.SetAttributeValue(Tts + "extent", FormattableString.Invariant($"{region.Width}% {region.Height}%"));
            }
            if (original?.DisplayAlign != region.DisplayAlign)
            {
                node.SetAttributeValue(Tts + "displayAlign", region.DisplayAlign == "" ? null : region.DisplayAlign);
            }
            if (original?.TextAlign != region.TextAlign)
            {
                node.SetAttributeValue(Tts + "textAlign", region.TextAlign == "" ? null : region.TextAlign);
            }
        }
    }
}
