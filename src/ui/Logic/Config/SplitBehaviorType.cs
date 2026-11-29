namespace Nikse.SubtitleEdit.Logic.Config;

/// <summary>
/// Where the minimum gap goes when a line is split at a user-chosen video position (SE 4's
/// "Split behavior", #17266). An automatic split (no video position) always centers the gap.
/// </summary>
public enum SplitBehaviorType
{
    /// <summary>The second line starts at the split point; the first line ends one gap earlier.</summary>
    GapLeft,

    /// <summary>Half the gap on each side of the split point (SE 4 default).</summary>
    GapCenter,

    /// <summary>The first line ends at the split point; the second line starts one gap later.</summary>
    GapRight,
}
