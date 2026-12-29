using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

/// <summary>
/// Each menu ranks its own direct children. Only named editor commands are eligible:
/// never use translated labels, file paths, selected text or command parameters as keys.
/// </summary>
internal static class FrequentMenuCommands
{
    private const int MinimumUses = 5;
    private const int MaximumHighlights = 3;

    // Many menu commands have no shortcut entry. Resolve their generated property names once
    // per editor, on first use, without keeping the window or any menu controls alive.
    private static readonly ConditionalWeakTable<MainViewModel, Dictionary<ICommand, string>> CommandNames = new();

    internal static string? CommandName(MainViewModel vm, ICommand? command)
    {
        if (command == null)
        {
            return null;
        }

        var names = CommandNames.GetValue(vm, static editor =>
        {
            var result = new Dictionary<ICommand, string>(ReferenceEqualityComparer.Instance);
            foreach (var property in typeof(MainViewModel).GetProperties())
            {
                if (typeof(IRelayCommand).IsAssignableFrom(property.PropertyType) &&
                    property.GetValue(editor) is ICommand action)
                {
                    result.TryAdd(action, property.Name);
                }
            }

            return result;
        });
        return names.GetValueOrDefault(command);
    }

    internal static void Record(string menu, string command, DateTimeOffset now)
    {
        if (!Se.Settings.Appearance.HighlightFrequentMenuCommands)
        {
            return;
        }

        var history = Se.Settings.General.MenuCommandHistory ??= [];
        var key = menu + "/" + command;
        if (!history.TryGetValue(key, out var usage) || usage == null)
        {
            history[key] = usage = new MenuCommandUsage();
        }

        usage.Record(now);
    }

    internal static IEnumerable<T> Top<T>(string menu, IEnumerable<T> items, Func<T, string?> name, DateTimeOffset now)
    {
        var history = Se.Settings.General.MenuCommandHistory;
        if (!Se.Settings.Appearance.HighlightFrequentMenuCommands || history == null || history.Count == 0)
        {
            return [];
        }

        return items.Select(item => (Item: item, Name: name(item)))
            .Where(x => x.Name != null)
            .DistinctBy(x => x.Name)
            .Select(x => (x.Item, Usage: history.GetValueOrDefault(menu + "/" + x.Name)))
            .Where(x => x.Usage is { Count: >= MinimumUses })
            .OrderByDescending(x => x.Usage!.ScoreAt(now))
            .ThenByDescending(x => x.Usage!.LastUsed)
            .Take(MaximumHighlights)
            .Select(x => x.Item);
    }

    internal static void Watch(MainViewModel vm, MenuFlyout flyout, string scope)
    {
        var refresh = Bind(vm, flyout.Items.OfType<MenuItem>(), scope);
        flyout.Opened += (_, _) => refresh();
    }

    internal static void Watch(MainViewModel vm, MenuItem parent, string scope)
    {
        var refresh = Bind(vm, parent.Items.OfType<MenuItem>(), scope);
        parent.SubmenuOpened += (_, e) =>
        {
            if (e.Source == parent)
            {
                refresh();
            }
        };
    }

    private static Action Bind(MainViewModel vm, IEnumerable<MenuItem> items, string scope)
    {
        // Some built-in toggles use Click or IsChecked instead of ICommand. Their
        // builders give them a stable Name. Never fall back to the displayed text.
        string? Id(MenuItem item) => item.Command == null ? item.Name : CommandName(vm, item.Command);

        var commands = items.Where(i => i.CommandParameter == null && i.Items.Count == 0 &&
            (i.Command != null || !string.IsNullOrEmpty(i.Name))).ToArray();
        foreach (var item in commands)
        {
            item.AddHandler(MenuItem.ClickEvent, (_, e) =>
            {
                if (e.Source == item && Se.Settings.Appearance.HighlightFrequentMenuCommands &&
                    Id(item) is { } name)
                {
                    Record(scope, name, DateTimeOffset.UtcNow);
                }
            }, RoutingStrategies.Bubble, handledEventsToo: true);
        }

        // Temporary style values leave bindings, access keys and the original header intact.
        var highlights = new List<IDisposable>(MaximumHighlights);
        return () =>
        {
            foreach (var highlight in highlights)
            {
                highlight.Dispose();
            }
            highlights.Clear();
            if (!Se.Settings.Appearance.HighlightFrequentMenuCommands)
            {
                return;
            }

            var visible = commands.Where(i => i.IsVisible && i.IsEffectivelyEnabled);
            foreach (var item in Top(scope, visible, Id, DateTimeOffset.UtcNow))
            {
                var style = item.SetValue(MenuItem.FontWeightProperty, FontWeight.SemiBold, BindingPriority.StyleTrigger);
                if (style != null)
                {
                    highlights.Add(style);
                }
            }
        };
    }
}
