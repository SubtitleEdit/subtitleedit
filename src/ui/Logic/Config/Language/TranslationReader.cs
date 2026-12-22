using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Logic.Config.Language;

internal static class TranslationReader
{
    private static readonly JsonDocumentOptions Options = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    // At startup we read one translation. Building serializer metadata and JIT-compiling
    // thousands of generated accessors costs more than reading the strings once.
    internal static SeLanguage? Read(Stream stream)
    {
        using var document = JsonDocument.Parse(stream, Options);
        return Read(document.RootElement);
    }

    internal static async Task<SeLanguage?> ReadAsync(Stream stream)
    {
        using var document = await JsonDocument.ParseAsync(stream, Options).ConfigureAwait(false);
        return Read(document.RootElement);
    }

    private static SeLanguage? Read(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var language = new SeLanguage();
        Apply(root, language);
        return language;
    }

    private static void Apply(JsonElement section, object target)
    {
        // Start from the English defaults. Only known public properties participate,
        // so older and newer translation files can omit or add keys.
        var values = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in section.EnumerateObject())
        {
            values[entry.Name] = entry.Value;
        }

        foreach (var property in target.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.SetMethod?.IsPublic != true || !values.TryGetValue(property.Name, out var value))
            {
                continue;
            }

            // A null translation is missing. In particular, never replace an entire
            // section with null since the editor reads its members during startup.
            if (value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            if (property.PropertyType == typeof(string))
            {
                property.SetValue(target, value.GetString());
            }
            else
            {
                Apply(value, property.GetValue(target)!);
            }
        }
    }
}
