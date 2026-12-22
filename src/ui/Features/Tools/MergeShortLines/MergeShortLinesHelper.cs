using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Tools.MergeShortLines;

public class MergeShortLinesResult
{
    public List<SubtitleLineViewModel> MergedSubtitles { get; }
    public List<MergeShortLinesItem> Fixes { get; }
    public int MergeCount { get; }

    public MergeShortLinesResult(List<SubtitleLineViewModel> mergedSubtitles, List<MergeShortLinesItem> fixes, int mergeCount)
    {
        MergedSubtitles = mergedSubtitles;
        Fixes = fixes;
        MergeCount = mergeCount;
    }
}

public static class MergeShortLinesHelper
{
    /// <param name="excludedLineIds">
    /// Lines the user has unticked: such a line is not merged into the line before it and
    /// starts a group of its own instead. A refused merge is still reported as an unticked
    /// fix so it stays in the list and can be ticked again.
    /// </param>
    public static MergeShortLinesResult Merge(
        List<SubtitleLineViewModel> subtitles,
        List<double> shotChanges,
        int singleLineMaxLength,
        int maxNumberOfLines,
        int gapThresholdMs,
        int unbreakLinesShorterThan,
        ISet<Guid>? excludedLineIds = null)
    {
        var fixes = new List<MergeShortLinesItem>();
        var mergeCount = 0;
        var maxCharactersPerSubtitle = maxNumberOfLines * singleLineMaxLength;

        var sortedShotChanges = SortShotChanges(shotChanges);
        var result = new List<SubtitleLineViewModel>(subtitles.Count);

        for (var index = 0; index < subtitles.Count; index++)
        {
            var baseVm = subtitles[index];
            var current = new SubtitleLineViewModel(baseVm);

            var j = index + 1;
            while (j < subtitles.Count)
            {
                var next = subtitles[j];

                // stop if there is a shot change between current and next
                var hasShotChangeBetween = HasShotChangeBetween(sortedShotChanges, current.EndTime.TotalSeconds, next.StartTime.TotalSeconds);
                if (hasShotChangeBetween)
                {
                    break;
                }

                // Check temporal proximity
                var gapMs = next.StartTime.TotalMilliseconds - current.EndTime.TotalMilliseconds;
                if (gapMs > gapThresholdMs)
                {
                    break;
                }

                // Check combined plain length limit
                var combinedPlain = HtmlUtil.RemoveHtmlTags((current.Text ?? string.Empty) + " " + (next.Text ?? string.Empty), true)
                    .Replace("\r\n", " ").Replace('\n', ' ').Trim();
                if (combinedPlain.Length > maxCharactersPerSubtitle)
                {
                    break;
                }

                // Try to wrap combined text within singleLineMaxLength and maxNumberOfLines
                var language = string.IsNullOrWhiteSpace(baseVm.Language) ? "en" : baseVm.Language;
                var combinedRaw = SubtitleMarkup.JoinFontSpans((current.Text ?? string.Empty).TrimEnd(), (next.Text ?? string.Empty).TrimStart(), " ");
                var wrapped = Utilities.AutoBreakLine(combinedRaw, singleLineMaxLength, unbreakLinesShorterThan, language);
                var lines = wrapped.SplitToLines();
                if (lines.Count > maxNumberOfLines)
                {
                    break;
                }

                // Check that each line doesn't exceed singleLineMaxLength
                var anyLineTooLong = lines.Any(line => HtmlUtil.RemoveHtmlTags(line, true).Length > singleLineMaxLength);
                if (anyLineTooLong)
                {
                    break;
                }

                var fixText = string.Format(Se.Language.Tools.MergeShortLines.MergedLineInfo, j + 1, index + 1, wrapped.Replace(Environment.NewLine, " ⏎ "));

                if (excludedLineIds != null && excludedLineIds.Contains(next.Id))
                {
                    // Unticked by the user: keep the candidate visible, but leave `next` alone
                    // so it heads the next group.
                    // Never end earlier than current already does: a short line inside a longer one
                    // (1-10 s + 2-3 s) must not cut the merged line down to 3 s.
                    var refused = new SubtitleLineViewModel(current) { Text = wrapped, EndTime = Max(current.EndTime, next.EndTime) };
                    refused.UpdateDuration();
                    fixes.Add(new MergeShortLinesItem(Se.Language.Tools.MergeShortLines.Title, index + 1, fixText, refused, next.Id)
                    {
                        Apply = false,
                    });
                    break;
                }

                // Merge
                current.Text = wrapped;
                current.EndTime = Max(current.EndTime, next.EndTime);
                current.UpdateDuration();
                mergeCount++;

                // fix item for this merge step
                fixes.Add(new MergeShortLinesItem(Se.Language.Tools.MergeShortLines.Title, index + 1, fixText, new SubtitleLineViewModel(current), next.Id));

                j++;
            }

            result.Add(current);
            // Skip the lines we merged into current
            index = j - 1;
        }

        return new MergeShortLinesResult(result, fixes, mergeCount);
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a >= b ? a : b;

    private static double[] SortShotChanges(List<double>? shotChanges)
    {
        if (shotChanges == null || shotChanges.Count == 0)
        {
            return Array.Empty<double>();
        }

        var sorted = shotChanges.ToArray();
        Array.Sort(sorted);
        return sorted;
    }

    /// <summary>
    /// True when a shot change lies strictly between the two times. A film has thousands of shot
    /// changes and this is asked once per adjacent line pair, so it is a binary search for the
    /// first shot change after <paramref name="afterSeconds"/> instead of a scan of the list.
    /// </summary>
    internal static bool HasShotChangeBetween(double[] sortedShotChanges, double afterSeconds, double beforeSeconds)
    {
        var low = 0;
        var high = sortedShotChanges.Length;
        while (low < high)
        {
            var mid = low + ((high - low) >> 1);
            if (sortedShotChanges[mid] > afterSeconds)
            {
                high = mid;
            }
            else
            {
                low = mid + 1;
            }
        }

        return low < sortedShotChanges.Length && sortedShotChanges[low] < beforeSeconds;
    }

    /// <param name="excludedLineIds">See <see cref="Merge"/>.</param>
    public static MergeShortLinesResult MergeWithHighlights(
        List<SubtitleLineViewModel> subtitles,
        List<double> shotChanges,
        int singleLineMaxLength,
        int maxNumberOfLines,
        int gapThresholdMs,
        int unbreakLinesShorterThan,
        ISet<Guid>? excludedLineIds = null)
    {
        var fixes = new List<MergeShortLinesItem>();
        var mergeCount = 0;
        var maxCharactersPerSubtitle = maxNumberOfLines * singleLineMaxLength;

        var sortedShotChanges = SortShotChanges(shotChanges);
        var result = new List<SubtitleLineViewModel>(subtitles.Count);

        for (var index = 0; index < subtitles.Count; index++)
        {
            var baseVm = subtitles[index];

            // Collect all lines that can be merged together
            var mergeGroup = new List<SubtitleLineViewModel> { new SubtitleLineViewModel(baseVm) };
            var combinedText = (baseVm.Text ?? string.Empty).TrimEnd();
            SubtitleLineViewModel? refused = null;

            var j = index + 1;
            while (j < subtitles.Count)
            {
                var next = subtitles[j];

                // stop if there is a shot change between current and next
                var lastInGroup = mergeGroup[^1];
                var hasShotChangeBetween = HasShotChangeBetween(sortedShotChanges, lastInGroup.EndTime.TotalSeconds, next.StartTime.TotalSeconds);
                if (hasShotChangeBetween)
                {
                    break;
                }

                // Check temporal proximity
                var gapMs = next.StartTime.TotalMilliseconds - lastInGroup.EndTime.TotalMilliseconds;
                if (gapMs > gapThresholdMs)
                {
                    break;
                }

                // Check combined plain length limit
                var testCombinedPlain = HtmlUtil.RemoveHtmlTags(combinedText + " " + (next.Text ?? string.Empty), true)
                    .Replace("\r\n", " ").Replace('\n', ' ').Trim();
                if (testCombinedPlain.Length > maxCharactersPerSubtitle)
                {
                    break;
                }

                // Try to wrap combined text within singleLineMaxLength and maxNumberOfLines
                var language = string.IsNullOrWhiteSpace(baseVm.Language) ? "en" : baseVm.Language;
                var testCombinedRaw = SubtitleMarkup.JoinFontSpans(combinedText, (next.Text ?? string.Empty).TrimStart(), " ");
                var wrapped = Utilities.AutoBreakLine(testCombinedRaw, singleLineMaxLength, unbreakLinesShorterThan, language);
                var lines = wrapped.SplitToLines();
                if (lines.Count > maxNumberOfLines)
                {
                    break;
                }

                // Check that each line doesn't exceed singleLineMaxLength
                var anyLineTooLong = lines.Any(line => HtmlUtil.RemoveHtmlTags(line, true).Length > singleLineMaxLength);
                if (anyLineTooLong)
                {
                    break;
                }

                if (excludedLineIds != null && excludedLineIds.Contains(next.Id))
                {
                    refused = next;
                    break;
                }

                // Add to merge group
                mergeGroup.Add(new SubtitleLineViewModel(next));
                combinedText = testCombinedRaw;
                j++;
            }

            // If we have a merge group with more than one line, create highlighted versions
            if (mergeGroup.Count > 1)
            {
                mergeCount += mergeGroup.Count - 1;

                // Build the text parts for highlighting
                var textParts = mergeGroup.Select(vm => (vm.Text ?? string.Empty).Trim()).ToList();

                // Create a highlighted line for each original subtitle in the group
                for (var k = 0; k < mergeGroup.Count; k++)
                {
                    var originalVm = mergeGroup[k];

                    // Build highlighted text: all parts joined, with the k-th part wrapped in <u>
                    var highlightedParts = new List<string>();
                    for (var p = 0; p < textParts.Count; p++)
                    {
                        if (p == k)
                        {
                            var part = textParts[p];
                            var font = SubtitleMarkup.GetFontWrapper(part);
                            highlightedParts.Add(font.Length == 0
                                ? "<u>" + part + "</u>"
                                : part.Insert(part.Length - "</font>".Length, "</u>").Insert(font.Length, "<u>"));
                        }
                        else
                        {
                            highlightedParts.Add(textParts[p]);
                        }
                    }

                    var highlightedText = highlightedParts.Aggregate((left, right) => SubtitleMarkup.JoinFontSpans(left, right, " "));
                    var language = string.IsNullOrWhiteSpace(originalVm.Language) ? "en" : originalVm.Language;
                    var wrappedHighlighted = Utilities.AutoBreakLine(highlightedText, singleLineMaxLength, unbreakLinesShorterThan, language);

                    // Create view model with original timecodes but highlighted text
                    var highlightedVm = new SubtitleLineViewModel(originalVm)
                    {
                        Text = wrappedHighlighted
                    };

                    result.Add(highlightedVm);

                    // The first line of a group is merged into by the others, not merged
                    // itself, so its row carries no checkbox.
                    fixes.Add(new MergeShortLinesItem(
                        Se.Language.Tools.MergeShortLines.Title,
                        index + k + 1,
                        $"Line {index + k + 1} - {highlightedVm.Text.Replace(Environment.NewLine, " ⏎ ")}",
                        highlightedVm,
                        originalVm.Id,
                        canToggle: k > 0));
                }
            }
            else
            {
                // No merge, just add the original line
                result.Add(mergeGroup[0]);
            }

            if (refused != null)
            {
                // Unticked by the user: keep the candidate visible, but leave the line alone so
                // it heads the next group.
                fixes.Add(new MergeShortLinesItem(
                    Se.Language.Tools.MergeShortLines.Title,
                    j + 1,
                    $"Line {j + 1} - {(refused.Text ?? string.Empty).Replace(Environment.NewLine, " ⏎ ")}",
                    new SubtitleLineViewModel(refused),
                    refused.Id)
                {
                    Apply = false,
                });
            }

            // Skip the lines we processed
            index = j - 1;
        }

        return new MergeShortLinesResult(result, fixes, mergeCount);
    }
}
