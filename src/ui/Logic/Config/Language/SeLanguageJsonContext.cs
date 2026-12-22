using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nikse.SubtitleEdit.Logic.Config.Language;

// Used for language selection and settings search. Keep the read options in sync
// with TranslationReader, which loads the initial translation.
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip)]
[JsonSerializable(typeof(SeLanguage))]
internal partial class SeLanguageJsonContext : JsonSerializerContext
{
}
