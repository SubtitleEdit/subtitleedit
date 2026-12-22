using System;
using System.Collections.Generic;
using System.Linq;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Edit.MultipleReplace;

/// <summary>
/// Merging categories and dropping duplicate rules - importing the same SE 4 rules from several
/// files left users with "Default", "Untitled", "Untitled-1"... holding the same rules (#17465).
/// </summary>
public static class RuleCategoryMerger
{
    /// <summary>
    /// Two rules are duplicates when they do the same thing: same find, replace, type and whole
    /// word. Description and active state do not change what a rule does, so they are ignored.
    /// </summary>
    public static string RuleKey(RuleTreeNode rule)
    {
        return string.Join("\u0001",
            rule.Type.ToString(),
            rule.IsWholeWordActive ? "1" : "0",
            rule.Find ?? string.Empty,
            rule.ReplaceWith ?? string.Empty);
    }

    /// <summary>
    /// Category names match ignoring case and surrounding spaces.
    /// </summary>
    public static bool SameCategoryName(string? a, string? b)
    {
        return string.Equals((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Appends <paramref name="rules"/> to the end of <paramref name="target"/> in order, skipping
    /// any rule already in the target (or earlier in <paramref name="rules"/>).
    /// </summary>
    /// <returns>How many rules were added and how many were skipped as duplicates.</returns>
    public static (int Added, int Skipped) AppendRules(RuleTreeNode target, IEnumerable<RuleTreeNode> rules)
    {
        if (target.SubNodes == null)
        {
            return (0, 0);
        }

        var existing = new HashSet<string>(target.SubNodes.Select(RuleKey), StringComparer.Ordinal);
        var added = 0;
        var skipped = 0;
        foreach (var rule in rules.ToList())
        {
            if (rule.IsCategory)
            {
                continue;
            }

            if (!existing.Add(RuleKey(rule)))
            {
                skipped++;
                continue;
            }

            rule.Parent = target;
            target.SubNodes.Add(rule);
            added++;
        }

        return (added, skipped);
    }

    /// <summary>
    /// Adds a rule to the end of the saved category with this name, which is created if needed.
    /// </summary>
    /// <returns>False if the category already has a rule that does the same.</returns>
    public static bool AddRule(SeEditMultipleReplace settings, string categoryName, MultipleReplaceRule rule)
    {
        var category = settings.Categories.FirstOrDefault(p => SameCategoryName(p.Name, categoryName));
        if (category == null)
        {
            category = new SeEditMultipleReplace.MultipleReplaceCategory { Name = categoryName, IsActive = true };
            settings.Categories.Add(category);
        }

        var key = RuleKey(new RuleTreeNode(null, rule));
        if (category.Rules.Any(p => RuleKey(new RuleTreeNode(null, p)) == key))
        {
            return false;
        }

        category.Rules.Add(rule);
        return true;
    }

    /// <summary>
    /// Removes the later copies of duplicate rules in a category; the first one stays where it is.
    /// </summary>
    /// <returns>How many rules were removed.</returns>
    public static int RemoveDuplicates(RuleTreeNode category)
    {
        if (category.SubNodes == null)
        {
            return 0;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var duplicates = category.SubNodes.Where(rule => !seen.Add(RuleKey(rule))).ToList();
        foreach (var rule in duplicates)
        {
            category.SubNodes.Remove(rule);
        }

        return duplicates.Count;
    }
}
