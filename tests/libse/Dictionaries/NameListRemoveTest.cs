using Nikse.SubtitleEdit.Core.Dictionaries;
using System.Xml.Linq;

namespace LibSETests.Dictionaries;

// #16472: removing a name always added it to the user file's blacklist, and Add refused any
// blacklisted name - so a name the user added, removed (spell-check Undo) and added again was
// never saved. Only shipped names need a blacklist entry to stay removed.
public class NameListRemoveTest : IDisposable
{
    private readonly string _folder;

    public NameListRemoveTest()
    {
        _folder = Path.Combine(Path.GetTempPath(), "SeNameListRemoveTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        File.WriteAllText(
            Path.Combine(_folder, "en_names.xml"),
            "<names><name>Shipped</name><blacklist></blacklist></names>");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    private NameList Load() => new NameList(_folder, "en_US", false, string.Empty);

    private string[] UserFileBlacklist() => XDocument.Load(Path.Combine(_folder, "en_names_user.xml"))
        .Root!.Elements("blacklist").Elements("name").Select(e => e.Value).ToArray();

    private string[] UserFileNames() => XDocument.Load(Path.Combine(_folder, "en_names_user.xml"))
        .Root!.Elements("name").Select(e => e.Value).ToArray();

    [Fact]
    public void Remove_UserAddedName_IsNotBlacklisted()
    {
        Assert.True(Load().Add("Zorbulon"));

        Assert.True(Load().Remove("Zorbulon"));

        Assert.DoesNotContain("Zorbulon", UserFileBlacklist());
        Assert.DoesNotContain("Zorbulon", UserFileNames());
        Assert.DoesNotContain("Zorbulon", Load().GetNames());
    }

    [Fact]
    public void Add_AfterRemove_IsSaved()
    {
        Load().Add("Zorbulon");
        Load().Remove("Zorbulon");

        Assert.True(Load().Add("Zorbulon"));

        Assert.Contains("Zorbulon", Load().GetNames());
    }

    [Fact]
    public void Remove_ShippedName_IsBlacklisted()
    {
        Assert.True(Load().Remove("Shipped"));

        Assert.Equal(new[] { "Shipped" }, UserFileBlacklist());
        Assert.DoesNotContain("Shipped", Load().GetNames());
    }

    [Fact]
    public void Add_BlacklistedShippedName_ClearsBlacklistEntry()
    {
        Load().Remove("Shipped");

        Assert.True(Load().Add("Shipped"));

        Assert.Empty(UserFileBlacklist());
        Assert.Contains("Shipped", Load().GetNames());
    }

    [Fact]
    public void AdjacentNodesAndUserOverridesSurviveReload()
    {
        File.WriteAllText(Path.Combine(_folder, "names.xml"),
            "<names><name>Bill</name><name>John</name><name>Mary</name></names>");
        File.WriteAllText(Path.Combine(_folder, "en_names.xml"),
            "<names><blacklist><name>Bill</name></blacklist><name>Local</name></names>");
        File.WriteAllText(Path.Combine(_folder, "en_names_user.xml"),
            "<names><blacklist><name>John</name><name>Mary</name></blacklist><name>First</name><name>Second</name></names>");

        var names = Load();
        Assert.Equal(["First", "Local", "Second"], names.GetNames().Order().ToArray());
        Assert.True(names.Add("Bill"));
        Assert.Contains("Bill", Load().GetNames());
        Assert.True(names.Remove("Bill"));
        Assert.DoesNotContain("Bill", Load().GetNames());
    }

    [Fact]
    public void MissingBlacklistAndRepeatedPaddedEntries()
    {
        File.WriteAllText(Path.Combine(_folder, "en_names_user.xml"),
            "<names><name> Padded </name><name>Padded</name></names>");
        var names = Load();
        Assert.True(names.Remove("Padded"));
        Assert.True(names.Remove("Shipped"));
        Assert.Empty(Load().GetAllNames());
        Assert.Equal(["Shipped"], UserFileBlacklist());
    }

    [Fact]
    public void SingleLetterAndLookupIndexesFollowEdits()
    {
        var names = Load();
        Assert.False(names.ContainsCaseInsensitive("x", out _));
        Assert.True(names.Add("X"));
        Assert.True(names.ContainsCaseInsensitive("x", out var spelling));
        Assert.Equal("X", spelling);
        Assert.True(names.Remove("X"));
        Assert.False(names.ContainsCaseInsensitive("x", out _));
        Assert.DoesNotContain("X", Load().GetNames());

        Assert.True(names.Add("New York"));
        Assert.True(names.IsInNamesMultiWordList("NEW YORK", "NEW YORK"));
        Assert.False(names.IsInNamesMultiWordList("New Yorkshire", "New"));
        Assert.False(names.IsInNamesMultiWordList("NotNew York", "York"));
        Assert.True(names.IsInNamesMultiWordList("New Yorkshire and (New York).", "New"));
        Assert.True(names.Remove("New York"));
        Assert.False(names.IsInNamesMultiWordList("NEW YORK", "NEW YORK"));
    }
}
