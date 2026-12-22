using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace Nikse.SubtitleEdit.Logic.Config.Language;

internal static class TranslationReader
{
    // At startup we read one translation. Building serializer metadata and JIT-compiling
    // thousands of generated accessors costs more than reading the strings once.
    internal static SeLanguage? Read(Stream stream)
    {
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
        });

        if (document.RootElement.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var language = new SeLanguage();
        Apply(document.RootElement, language);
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

            if (property.PropertyType == typeof(string) || value.ValueKind == JsonValueKind.Null)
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
