using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Features.Edit.MultipleReplace;

/// <summary>
/// Runs the saved Multiple replace rules over a subtitle without the window - for Batch convert
/// and for speech-to-text post-processing (#17588). A regex rule that will not compile is skipped
/// and logged, and one that hits the match timeout is skipped for the rest of the subtitle, so a
/// bad rule never takes an unattended run down with it.
/// </summary>
public class MultipleReplaceApplier
{
    private readonly string _logName;
    private readonly Dictionary<string, Regex> _compiledRegExList = new();

    /// <param name="logName">Prefix for log lines, e.g. "Batch convert, multiple replace".</param>
    public MultipleReplaceApplier(string logName)
    {
        _logName = logName;
    }

    /// <summary>
    /// Applies the active rules of the active categories to every line, in place; timings are
    /// left alone. Returns the number of lines changed.
    /// </summary>
    public int Apply(Subtitle subtitle)
    {
        var changedLines = 0;
        var replaceExpressions = BuildReplaceExpressions();

        // Patterns the match timeout stopped. Retried on the next file - a pattern can be
        // pathological on one line and harmless on the rest of the batch.
        var timedOut = new HashSet<string>();

        for (var i = 0; i < subtitle.Paragraphs.Count; i++)
        {
            var p = subtitle.Paragraphs[i];
            var hit = false;
            var newText = p.Text;
            var ruleInfo = string.Empty;
            foreach (var item in replaceExpressions)
            {
                if (item.WholeWordRegex != null)
                {
                    if (timedOut.Contains(item.FindWhat))
                    {
                        continue;
                    }

                    try
                    {
                        if (item.WholeWordRegex.IsMatch(newText))
                        {
                            hit = true;
                            ruleInfo = string.IsNullOrEmpty(ruleInfo) ? item.RuleInfo : $"{ruleInfo} + {item.RuleInfo}";

                            // An evaluator so the replacement is literal text - a "$" in it is not a group reference.
                            newText = item.WholeWordRegex.Replace(newText, _ => item.ReplaceWith);
                        }
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        SeLogger.Error($"{_logName}: {DescribeRule(item)} timed out on line {i + 1} - skipping it for the rest of this subtitle");
                        timedOut.Add(item.FindWhat);
                    }
                }
                else if (item.SearchType == ReplaceExpression.SearchCaseSensitive)
                {
                    if (newText.Contains(item.FindWhat))
                    {
                        hit = true;
                        ruleInfo = string.IsNullOrEmpty(ruleInfo) ? item.RuleInfo : $"{ruleInfo} + {item.RuleInfo}";
                        newText = newText.Replace(item.FindWhat, item.ReplaceWith);
                    }
                }
                else if (item.SearchType == ReplaceExpression.SearchRegEx)
                {
                    if (timedOut.Contains(item.FindWhat) ||
                        !_compiledRegExList.TryGetValue(item.FindWhat, out var r))
                    {
                        continue; // pattern did not compile, or already gave up - both logged
                    }

                    try
                    {
                        if (RegexUtils.IsMatchNewLineSafe(r, newText))
                        {
                            var replaced = RegexUtils.ReplaceNewLineSafe(r, newText, item.ReplaceWith);
                            hit = true;
                            ruleInfo = string.IsNullOrEmpty(ruleInfo) ? item.RuleInfo : $"{ruleInfo} + {item.RuleInfo}";
                            newText = replaced;
                        }
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        // Leave the line alone rather than the whole batch: the timeout already
                        // cost five seconds here and every remaining line would cost the same.
                        SeLogger.Error($"{_logName}: {DescribeRule(item)} timed out on line {i + 1} - skipping it for the rest of this subtitle");
                        timedOut.Add(item.FindWhat);
                    }
                }
                else
                {
                    var index = newText.IndexOf(item.FindWhat, StringComparison.OrdinalIgnoreCase);
                    if (index >= 0)
                    {
                        hit = true;
                        ruleInfo = string.IsNullOrEmpty(ruleInfo) ? item.RuleInfo : $"{ruleInfo} + {item.RuleInfo}";
                        do
                        {
                            newText = newText.Remove(index, item.FindWhat.Length).Insert(index, item.ReplaceWith);
                            index = newText.IndexOf(item.FindWhat, index + item.ReplaceWith.Length,
                                StringComparison.OrdinalIgnoreCase);
                        } while (index >= 0);
                    }
                }
            }

            if (hit && newText != p.Text)
            {
                p.Text = newText;
                changedLines++;
            }
        }

        return changedLines;
    }

    private HashSet<ReplaceExpression> BuildReplaceExpressions()
    {
        var replaceExpressions = new HashSet<ReplaceExpression>();
        foreach (var category in Se.Settings.Edit.MultipleReplace.Categories.Where(p => p.IsActive))
        {
            foreach (var rule in category.Rules.Where(p => p.Active && !string.IsNullOrEmpty(p.Find)))
            {
                var isRegex = rule.Type.ToString() == ReplaceExpression.SearchTypeRegularExpression;
                var findWhat = isRegex ? RegexUtils.FixNewLine(rule.Find) : rule.Find;
                var replaceWith = isRegex ? RegexUtils.FixNewLine(rule.ReplaceWith) : rule.ReplaceWith;

                var mpi = new ReplaceExpression(findWhat, replaceWith, rule.Type.ToString(), category.Name + ": " + rule.Description);
                if (rule.WholeWord && !isRegex)
                {
                    // "Whole word" (#15510): "Zeyn" must not match inside "Zeynep" - the same regex
                    // the Multiple replace window runs.
                    mpi.WholeWordRegex = ReplaceExpression.CreateWholeWordRegex(findWhat, mpi.SearchType != ReplaceExpression.SearchCaseSensitive);
                }

                if (mpi.SearchType == ReplaceExpression.SearchRegEx && !_compiledRegExList.ContainsKey(findWhat))
                {
                    try
                    {
                        // With the match timeout, so a pattern with catastrophic backtracking cannot
                        // stall an unattended run (batch convert, speech-to-text).
                        _compiledRegExList.Add(findWhat,
                            new Regex(findWhat, RegexOptions.Compiled | RegexOptions.Multiline, RegexUtils.UserPatternMatchTimeout));
                    }
                    catch (ArgumentException exception)
                    {
                        // One saved rule that will not compile used to throw out of here and fail
                        // every file in the batch with an opaque "parsing ..." status, naming
                        // neither the rule nor the category. Skip the rule and carry on, the way
                        // the Multiple replace window does (#13534).
                        SeLogger.Error(exception, $"{_logName}: skipping rule with invalid regular expression '{findWhat}' in category '{category.Name}'");
                        continue;
                    }
                }

                replaceExpressions.Add(mpi);
            }
        }

        return replaceExpressions;
    }

    /// <summary>
    /// A rule named so the log pinpoints it. RuleInfo is "category: description" and a description
    /// is optional - and not unique when it is there - so the pattern is what actually identifies
    /// the rule in the user's list.
    /// </summary>
    public static string DescribeRule(ReplaceExpression item)
    {
        var info = (item.RuleInfo ?? string.Empty).TrimEnd();
        info = info.TrimEnd(':').TrimEnd();

        return string.IsNullOrEmpty(info)
            ? $"rule '{item.FindWhat}'"
            : $"rule '{item.FindWhat}' ({info})";
    }
}
