using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nikse.SubtitleEdit.Logic.Config.Language;

// Used by settings search. Keep the read options in sync with TranslationReader.
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip)]
[JsonSerializable(typeof(SeLanguage))]
internal partial class SeLanguageJsonContext : JsonSerializerContext
{
}
