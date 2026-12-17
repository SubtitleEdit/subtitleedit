using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.Core.Dictionaries;

namespace Nikse.SubtitleEdit.Logic.Dictionaries;

public class SeNamesList : INamesList
{
    private NameList? _names;
    private HashSet<string> _languageAbbreviations = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _abbreviations = new(StringComparer.OrdinalIgnoreCase);
    private int _loadGeneration;
    public string LanguageName { get; private set; } = "en";

    public async Task LoadAsync(string dictionaryFolder, string languageCode)
    {
        // A slower earlier load must not overwrite the last language requested.
        var generation = ++_loadGeneration;
        var loaded = await Task.Run(() => (
            Names: new NameList(dictionaryFolder, languageCode, false, string.Empty),
            Abbreviations: AbbreviationList.Load(dictionaryFolder, languageCode)));
        if (generation != _loadGeneration)
        {
            return;
        }

        LanguageName = languageCode;
        _names = loaded.Names;
        _languageAbbreviations = loaded.Abbreviations;
        RefreshAbbreviations();
    }

    private void RefreshAbbreviations()
    {
        _abbreviations.Clear();
        _abbreviations.UnionWith(_languageAbbreviations);
        foreach (var name in GetNames())
        {
            if (name.EndsWith('.'))
            {
                _abbreviations.Add(name);
            }
        }
    }

    public bool Add(string name)
    {
        if (_names == null || !_names.Add(name))
        {
            return false;
        }

        RefreshAbbreviations();
        return true;
    }

    public bool Remove(string name)
    {
        if (_names == null || !_names.Remove(name))
        {
            return false;
        }

        RefreshAbbreviations();
        return true;
    }

    public List<string> GetAllNames() => _names?.GetAllNames() ?? [];
    public HashSet<string> GetNames() => _names?.GetNames() ?? [];
    public HashSet<string> GetMultiNames() => _names?.GetMultiNames() ?? [];
    public bool IsName(string candidate) => _names?.GetNames().Contains(candidate) == true;
    public HashSet<string> GetAbbreviations() => _abbreviations;

    public bool IsInNamesMultiWordList(string input, string word) =>
        _names?.IsInNamesMultiWordList(input, word) == true;

    public bool ContainsCaseInsensitive(string name, out string newName)
    {
        if (_names != null && _names.ContainsCaseInsensitive(name, out newName))
        {
            return true;
        }

        newName = string.Empty;
        return false;
    }
}
