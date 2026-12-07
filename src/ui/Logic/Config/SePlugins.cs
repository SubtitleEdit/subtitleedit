using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Logic.Config;

public class SePlugins
{
    /// <summary>
    /// Per-plugin settings, keyed by plugin name. The value is the raw JSON blob the
    /// plugin returned in its last response, handed back unchanged on the next run.
    /// </summary>
    public Dictionary<string, string> Settings { get; set; } = new();

    /// <summary>
    /// Per-plugin settings schema version, keyed by plugin name. Stored verbatim from
    /// the plugin's response and handed back in the next request so the plugin can
    /// migrate (or reset) old settings when it changes its own schema.
    /// </summary>
    public Dictionary<string, int> SettingsVersions { get; set; } = new();

    /// <summary>Names of installed plugins the user has disabled; they are hidden from the menu.</summary>
    public List<string> DisabledPluginNames { get; set; } = new();

    /// <summary>Names of plugins shown as a button in the main toolbar (Options > Settings > Toolbar).</summary>
    public List<string> ToolbarPluginNames { get; set; } = new();

    /// <summary>
    /// Toolbar icon per plugin name: one of the theme's Plugin* icons, or "Custom" for the
    /// plugin's own icon. Kept when the button is hidden, so showing it again keeps the choice.
    /// </summary>
    public Dictionary<string, string> ToolbarIcons { get; set; } = new();

    /// <summary>
    /// Which lines a plugin is applied to when only some lines are selected: <see cref="ApplyToLinesAsk"/>
    /// prompts every time, <see cref="ApplyToLinesSelected"/> / <see cref="ApplyToLinesAll"/> skip the
    /// prompt (set via "Do not ask again" in the prompt or in Manage plugins).
    /// </summary>
    public string ApplyToLines { get; set; } = ApplyToLinesAsk;

    public const string ApplyToLinesAsk = "Ask";
    public const string ApplyToLinesSelected = "Selected";
    public const string ApplyToLinesAll = "All";
}
