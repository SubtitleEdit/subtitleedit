using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;

namespace Nikse.SubtitleEdit.Core.Dictionaries
{
    public class NameList
    {
        private readonly string _dictionaryFolder;
        private readonly HashSet<string> _namesList;
        private readonly HashSet<string> _namesMultiList;
        private readonly HashSet<string> _namesMultiListUppercase;

        // Names from the shipped lists (not the user file) - only these need a blacklist entry to
        // stay removed; a name that only lives in the user file is gone once its node is deleted.
        private readonly HashSet<string> _shippedNames;

        // Lazy reverse index for IsInNamesMultiWordList, see GetMultiNamePartIndex.
        private Dictionary<string, List<string>> _namesMultiListParts;
        public string LanguageName { get; private set; }

        public NameList(string dictionaryFolder, string languageName, bool useOnlineNameList, string namesUrl)
        {
            _dictionaryFolder = dictionaryFolder;
            LanguageName = languageName;

            _namesList = new HashSet<string>();
            _namesMultiList = new HashSet<string>();
            _namesMultiListUppercase = new HashSet<string>();

            _shippedNames = new HashSet<string>();

            var userNames = new HashSet<string>();
            var userExclusions = new HashSet<string>();
            var exclusions = new HashSet<string>();
            LoadNamesList(GetLocalNamesUserFileName(), userNames, userExclusions);
            LoadNamesList(GetLocalNamesFileName(), _shippedNames, exclusions); // e.g: en_names.xml (culture sensitive)
            LoadNamesList(GetLocalCultureNamesFileName(), _shippedNames, exclusions); // e.g: pt_BR_names.xml (region specific)
            if (useOnlineNameList && !string.IsNullOrEmpty(namesUrl))
            {
                try
                {
                    //LoadNamesList(Configuration.Settings.WordLists.NamesUrl);
                }
                catch (Exception exception)
                {
                    System.Diagnostics.Debug.WriteLine(exception.Message);
                }
            }
            else
            {
                LoadNamesList(Path.Combine(_dictionaryFolder, "names.xml"), _shippedNames, exclusions);
            }

            // User exclusions win within the user file. An explicit user addition
            // can still restore a name excluded by a shipped list (e.g. Bill).
            exclusions.ExceptWith(userNames);
            exclusions.UnionWith(userExclusions);
            _namesList.ExceptWith(exclusions);
            _namesMultiList.ExceptWith(exclusions);
            RebuildMultiNameIndex();
        }

        private void RebuildMultiNameIndex()
        {
            _namesMultiListParts = null;
            _namesMultiListCaseInsensitive = null;
            _namesMultiListUppercase.Clear();
            foreach (var name in _namesMultiList)
            {
                _namesMultiListUppercase.Add(name.ToUpperInvariant());
            }
        }

        public List<string> GetAllNames()
        {
            var list = new List<string>(_namesList.Count + _namesMultiList.Count);
            list.AddRange(_namesList);
            list.AddRange(_namesMultiList);
            return list;
        }

        public HashSet<string> GetNames()
        {
            return _namesList;
        }

        public HashSet<string> GetMultiNames()
        {
            return _namesMultiList;
        }

        private string GetLocalNamesUserFileName()
        {
            var fileName = GetLocalNamesFileName();
            return fileName.Remove(fileName.Length - 4) + "_user.xml";
        }

        /// <summary>
        /// Returns two letters ISO language name (Neutral culture).
        /// </summary>
        private string GetLocalNamesFileName()
        {
            // Converts e.g en_US => en (Neutral culture).
            string twoLetterIsoLanguageName = LanguageName;
            if (LanguageName.Length > 2)
            {
                twoLetterIsoLanguageName = LanguageName.Substring(0, 2);
            }

            return Path.Combine(_dictionaryFolder, twoLetterIsoLanguageName + "_names.xml");
        }

        /// <summary>
        /// Region specific names file, e.g. pt_BR_names.xml. Portuguese ships one list per region
        /// (pt_PT / pt_BR) and no neutral pt_names.xml, so without this they were never loaded.
        /// Returns an empty string for a neutral language name; LoadNamesList ignores a missing file.
        /// </summary>
        private string GetLocalCultureNamesFileName()
        {
            if (LanguageName.Length <= 2)
            {
                return string.Empty;
            }

            return Path.Combine(_dictionaryFolder, LanguageName + "_names.xml");
        }

        private void LoadNamesList(string fileNameOrUrl, HashSet<string> loadedNames, HashSet<string> exclusions)
        {
            if (string.IsNullOrEmpty(fileNameOrUrl) ||
                !File.Exists(fileNameOrUrl) &&
                !fileNameOrUrl.StartsWith("http", StringComparison.InvariantCultureIgnoreCase) &&
                !fileNameOrUrl.StartsWith("\\", StringComparison.InvariantCultureIgnoreCase))
            {
                return;
            }

            try
            {
                using (var reader = XmlReader.Create(fileNameOrUrl))
                {
                    reader.MoveToContent();
                    var inBlacklist = false;
                    while (!reader.EOF)
                    {
                        if (reader.Name == "blacklist")
                        {
                            inBlacklist = reader.NodeType == XmlNodeType.Element && !reader.IsEmptyElement;
                        }
                        else if (reader.NodeType == XmlNodeType.Element && reader.Name == "name")
                        {
                            // This advances to the following node, which may itself be a name.
                            var name = reader.ReadElementContentAsString().Trim();
                            if (name.Length > 0)
                            {
                                if (inBlacklist)
                                {
                                    exclusions.Add(name);
                                }
                                else
                                {
                                    loadedNames.Add(name);
                                    (name.Contains(' ') ? _namesMultiList : _namesList).Add(name);
                                }
                            }

                            continue;
                        }

                        reader.Read();
                    }
                }
            }
            catch (Exception ex)
            {
                throw new Exception("NameList: Unable to read name list file: " + fileNameOrUrl, ex);
            }
        }

        public bool Remove(string name)
        {
            name = name.Trim();
            if (!_namesList.Contains(name) && !_namesMultiList.Contains(name))
            {
                return false;
            }

            try
            {
                SaveUserEntry(name, false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                return false;
            }

            if (_namesMultiList.Remove(name))
            {
                RebuildMultiNameIndex();
            }
            else
            {
                _namesList.Remove(name);
                _namesListCaseInsensitive = null;
            }

            return true;
        }

        public bool Add(string name)
        {
            name = name.RemoveControlCharacters().Trim();
            if (name.Length == 0 || !name.ContainsLetter() || _namesList.Contains(name) || _namesMultiList.Contains(name))
            {
                return false;
            }

            SaveUserEntry(name, true);
            if (name.Contains(' '))
            {
                _namesMultiList.Add(name);
                RebuildMultiNameIndex();
            }
            else
            {
                _namesList.Add(name);
                _namesListCaseInsensitive = null;
            }

            return true;
        }

        private void SaveUserEntry(string name, bool add)
        {
            var fileName = GetLocalNamesUserFileName();
            var doc = CreateDocument(fileName);
            var root = doc.DocumentElement;
            // Match the loader's trimming and remove every copy before writing the new state.
            foreach (var node in root.SelectNodes("name | blacklist/name").Cast<XmlNode>().ToList())
            {
                if (node.InnerText.Trim() == name)
                {
                    node.ParentNode.RemoveChild(node);
                }
            }

            // Only a shipped name needs an exclusion to stay removed after reload.
            if (add || _shippedNames.Contains(name))
            {
                var parent = add
                    ? root
                    : root.SelectSingleNode("blacklist") ?? root.AppendChild(doc.CreateElement("blacklist"));
                var node = doc.CreateElement("name");
                node.InnerText = name;
                parent.AppendChild(node);
            }

            doc.Save(fileName);
        }

        private static XmlDocument CreateDocument(string fileName)
        {
            var xmlDocument = new XmlDocument { XmlResolver = null };
            if (File.Exists(fileName))
            {
                xmlDocument.Load(fileName);
            }
            else
            {
                xmlDocument.LoadXml("<names><blacklist></blacklist></names>");
            }

            return xmlDocument;
        }

        public bool IsInNamesMultiWordList(string input, string word)
        {
            if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(word))
            {
                return false;
            }

            if (_namesMultiList.Contains(word))
            {
                return true;
            }

            if (_namesMultiListUppercase.Contains(word))
            {
                return true;
            }

            // This runs once per word of every line during spell check (and up to four times per
            // word from the OCR fix engine), so the common answer - "this word is not part of any
            // multi-word name" - must be a single lookup. Scanning all several hundred multi-word
            // names, with three string concatenations each, plus normalizing the whole line first,
            // was pure waste for every ordinary word.
            if (!GetMultiNamePartIndex().TryGetValue(word, out var candidates))
            {
                return false;
            }

            var text = input.Replace(Environment.NewLine, " ");
            text = text.FixExtraSpaces();

            foreach (var multiWordName in candidates)
            {
                var start = text.IndexOf(multiWordName, StringComparison.Ordinal);
                while (start >= 0)
                {
                    var end = start + multiWordName.Length;
                    if ((start == 0 || !char.IsLetterOrDigit(text[start - 1])) &&
                        (end == text.Length || !char.IsLetterOrDigit(text[end])))
                    {
                        return true;
                    }

                    start = text.IndexOf(multiWordName, start + 1, StringComparison.Ordinal);
                }
            }

            return false;
        }

        /// <summary>
        /// Each space-delimited part of every multi-word name, mapped to the names containing it -
        /// exactly the names the scan in <see cref="IsInNamesMultiWordList"/> could accept for that
        /// word. Built on first use and dropped whenever the multi-word list changes.
        /// </summary>
        private Dictionary<string, List<string>> GetMultiNamePartIndex()
        {
            var index = _namesMultiListParts;
            if (index != null)
            {
                return index;
            }

            index = new Dictionary<string, List<string>>();
            foreach (var multiWordName in _namesMultiList)
            {
                foreach (var part in multiWordName.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!index.TryGetValue(part, out var names))
                    {
                        names = new List<string>();
                        index[part] = names;
                    }

                    names.Add(multiWordName);
                }
            }

            _namesMultiListParts = index;
            return index;
        }

        // Case-insensitive views of the two name sets, built on first use and dropped whenever
        // the sets change (same lifetime as _namesMultiListParts). The lookup used to walk the
        // whole set with OrdinalIgnoreCase Equals per name candidate per line.
        private Dictionary<string, string> _namesListCaseInsensitive;
        private Dictionary<string, string> _namesMultiListCaseInsensitive;

        private static Dictionary<string, string> BuildCaseInsensitiveIndex(HashSet<string> names)
        {
            var index = new Dictionary<string, string>(names.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var n in names)
            {
                // First entry in set order wins, as the replaced foreach did.
                if (!index.ContainsKey(n))
                {
                    index.Add(n, n);
                }
            }

            return index;
        }

        public bool ContainsCaseInsensitive(string name, out string newName)
        {
            newName = null;
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            Dictionary<string, string> index;
            if (name.Contains(' '))
            {
                index = _namesMultiListCaseInsensitive ?? (_namesMultiListCaseInsensitive = BuildCaseInsensitiveIndex(_namesMultiList));
            }
            else
            {
                index = _namesListCaseInsensitive ?? (_namesListCaseInsensitive = BuildCaseInsensitiveIndex(_namesList));
            }

            if (index.TryGetValue(name, out var found))
            {
                newName = found;
                return true;
            }

            return false;
        }

        public static async Task<NameList> CreateAsync(string dictionaryFolder, string languageName, bool useOnlineNameList, string namesUrl)
        {
            return await Task.Run(() => new NameList(dictionaryFolder, languageName, useOnlineNameList, namesUrl));
        }
    }
}