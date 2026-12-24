using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

/// <param name="Text">
/// The word or phrase in lower case. A "*" at the end matches any ending ("fuck*" matches "fucker").
/// </param>
/// <param name="Replacement">What a cloned voice says instead.</param>
/// <param name="IsMild">Only looked for when the user asks for mild words too.</param>
public sealed record SwearWord(string Text, string Replacement, bool IsMild);

/// <summary>
/// The swear word list of each language: &lt;lang&gt;_SwearWords.xml in the dictionaries folder. That
/// file is replaced on every upgrade, so the user's edits go in &lt;lang&gt;_SwearWords_User.xml -
/// the same split as the "do not break after" lists (#16375).
/// </summary>
public static class SwearWordListFile
{
    private const string FileNameSuffix = "_SwearWords.xml";
    private const string UserFileNameSuffix = "_SwearWords_User.xml";

    private const string RootElement = "SwearWords";
    private const string WordElement = "Word";
    private const string RemovedElement = "Removed";
    private const string TextAttribute = "Text";
    private const string ReplacementAttribute = "Replacement";
    private const string MildAttribute = "Mild";

    /// <summary>The two-letter codes that have a list, shipped or made by the user.</summary>
    public static List<string> GetLanguages(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return new List<string>();
        }

        return Directory.GetFiles(folder, "*_SwearWords*.xml")
            .Select(Path.GetFileName)
            .Where(name => name!.EndsWith(FileNameSuffix, StringComparison.OrdinalIgnoreCase) ||
                           name.EndsWith(UserFileNameSuffix, StringComparison.OrdinalIgnoreCase))
            .Select(name => name![..name!.IndexOf('_')].ToLowerInvariant())
            .Distinct()
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The shipped list with the user's additions, changes and removals applied.</summary>
    public static List<SwearWord> Load(string folder, string language)
    {
        var (changed, removed) = ReadFile(Path.Combine(folder, language + UserFileNameSuffix));
        var changedByText = changed.ToDictionary(p => p.Text);
        var result = new List<SwearWord>();
        foreach (var word in LoadShipped(folder, language))
        {
            if (changedByText.Remove(word.Text, out var userWord))
            {
                result.Add(userWord);
            }
            else if (!removed.Contains(word.Text))
            {
                result.Add(word);
            }
        }

        result.AddRange(changed.Where(p => changedByText.ContainsKey(p.Text)));
        return result;
    }

    public static List<SwearWord> LoadShipped(string folder, string language) =>
        ReadFile(Path.Combine(folder, language + FileNameSuffix)).Words;

    /// <summary>Saves only what differs from the shipped list; with no difference the user file is deleted.</summary>
    public static void Save(string folder, string language, IEnumerable<SwearWord> words)
    {
        var wanted = Clean(words);
        var shipped = LoadShipped(folder, language);
        var shippedSet = shipped.ToHashSet();
        var wantedTexts = wanted.Select(p => p.Text).ToHashSet();

        var changed = wanted.Where(p => !shippedSet.Contains(p)).ToList();
        var removed = shipped.Where(p => !wantedTexts.Contains(p.Text)).ToList();
        var fileName = Path.Combine(folder, language + UserFileNameSuffix);
        if (changed.Count == 0 && removed.Count == 0)
        {
            File.Delete(fileName);
            return;
        }

        Directory.CreateDirectory(folder);
        new XDocument(new XElement(RootElement,
            changed.Select(ToElement),
            removed.Select(p => new XElement(RemovedElement, new XAttribute(TextAttribute, p.Text))))).Save(fileName);
    }

    private static XElement ToElement(SwearWord word)
    {
        var element = new XElement(WordElement,
            new XAttribute(TextAttribute, word.Text),
            new XAttribute(ReplacementAttribute, word.Replacement));
        if (word.IsMild)
        {
            element.Add(new XAttribute(MildAttribute, "true"));
        }

        return element;
    }

    private static (List<SwearWord> Words, HashSet<string> Removed) ReadFile(string fileName)
    {
        if (!File.Exists(fileName))
        {
            return (new List<SwearWord>(), new HashSet<string>());
        }

        XElement root;
        try
        {
            root = XDocument.Load(fileName).Root!;
        }
        catch (XmlException exception)
        {
            // A file edited by hand can be broken; the rest of the lists still work.
            Se.LogError(exception, "Could not read " + fileName);
            return (new List<SwearWord>(), new HashSet<string>());
        }

        var words = root.Elements(WordElement).Select(p => new SwearWord(
            (string?)p.Attribute(TextAttribute) ?? string.Empty,
            (string?)p.Attribute(ReplacementAttribute) ?? string.Empty,
            string.Equals((string?)p.Attribute(MildAttribute), "true", StringComparison.OrdinalIgnoreCase)));
        return (Clean(words), root.Elements(RemovedElement).Select(p => (string?)p.Attribute(TextAttribute) ?? string.Empty).ToHashSet());
    }

    /// <summary>Lower case, no empty entries, and one entry per word.</summary>
    private static List<SwearWord> Clean(IEnumerable<SwearWord> words) => words
        .Select(p => p with { Text = p.Text.Trim().ToLowerInvariant(), Replacement = p.Replacement.Trim() })
        .Where(p => p.Text.Trim('*', ' ').Length > 0)
        .DistinctBy(p => p.Text)
        .ToList();
}
