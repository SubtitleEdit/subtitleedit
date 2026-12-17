using System.Text.RegularExpressions;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

/// <summary>
/// Check literal help destinations against the same headings used by the macOS Help menu.
/// </summary>
public class HelpLinksResolveTests
{
    private static readonly Regex ShowHelpRegex =
        new("""\b(?:ShowHelp\(|CloseOnEscapeOrShowHelp\([^,]+,[^,]+,)\s*"(?<name>[^"]+)"(?:,\s*"(?<section>[^"]+)")?\s*\)""", RegexOptions.Compiled);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SubtitleEdit.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Fact]
    public void EveryHelpTargetHasAPageAndAnyRequestedSection()
    {
        var root = FindRepoRoot();
        var uiDir = Path.Combine(root, "src", "ui");
        var docsDir = Path.Combine(root, "docs");

        var missing = new List<string>();
        var found = 0;

        foreach (var file in Directory.EnumerateFiles(uiDir, "*.cs", SearchOption.AllDirectories))
        {
            foreach (Match m in ShowHelpRegex.Matches(File.ReadAllText(file)))
            {
                var name = m.Groups["name"].Value; // e.g. "features/spell-check" or "index"
                var mdPath = Path.Combine(docsDir, name.Replace('/', Path.DirectorySeparatorChar) + ".md");
                var section = m.Groups["section"].Value;
                if (!File.Exists(mdPath))
                {
                    missing.Add($"{name} (in {Path.GetFileName(file)}) -> {mdPath}");
                }
                else if (section.Length > 0 && !HelpTopicIndex.Parse(name, File.ReadAllText(mdPath)).Any(t => t.Anchor == section))
                {
                    missing.Add($"{name}#{section} (in {Path.GetFileName(file)})");
                }
                else
                {
                    found++;
                }
            }
        }

        Assert.True(found > 0, "No ShowHelp(...) calls found — test wiring is broken.");
        Assert.True(missing.Count == 0, "Missing Help pages or sections:\n" + string.Join("\n", missing));
    }
}
