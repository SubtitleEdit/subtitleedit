using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Settings;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.UiLogic.Translate;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nikse.SubtitleEdit.UiLogic.Http;

namespace Nikse.SubtitleEdit.UiLogic.AutoTranslate
{
    public class ChatGptTranslate : IAutoTranslator, ILineBreakPreservingTranslator, IDisposable
    {
        private static readonly Regex UnicodeRegex = new Regex(@"\\u([0-9a-fA-F]{4})", RegexOptions.Compiled);
        private static readonly Regex PreambleRegex = new Regex(@"^(Here is|Here's) [a-zA-Z ,]+:", RegexOptions.Compiled);
        private static readonly Regex BrTagRegex = new Regex(@"<br\s*/?>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private HttpClient _httpClient = null!;

        public static string StaticName { get; set; } = "ChatGPT";
        public override string ToString() => StaticName;
        public string Name => StaticName;
        public string Url => "https://chat.openai.com/";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1500;
        /// <summary>
        /// Default when no model is configured. A mini model: cheap, broadly available on every
        /// account tier, and served by the chat/completions endpoint this engine calls.
        /// </summary>
        public static string DefaultModel => "gpt-5.4-mini";

        // Only models served by /v1/chat/completions belong here. The "-pro" models are
        // responses-endpoint only and fail with "This is not a chat model" (#12078), and
        // gpt-oss-120b is an open-weights model not hosted on api.openai.com at all.
        public static string[] Models => new[]
        {
            "gpt-6.3-astra",
            "gpt-6.2-astra",
            "gpt-6.2-sol",
            "gpt-6.1-sol",
            "gpt-6.1-terra",
            "gpt-6-astra",
            "gpt-6-sol", "gpt-6-luna",
            "gpt-5.6-sol", "gpt-5.6-terra", "gpt-5.6-luna",
            "gpt-5.5",
            "gpt-5.4", "gpt-5.4-mini", "gpt-5.4-nano",
            "gpt-5.2",
            "gpt-5.1",
            "gpt-4.1", "gpt-4.1-mini",
        };

        /// <summary>
        /// Models OpenAI has shut down (see https://developers.openai.com/api/docs/deprecations).
        /// A saved setting pointing at one of these is moved to <see cref="DefaultModel"/> on the official endpoint.
        /// </summary>
        public static readonly HashSet<string> RetiredModels = new(StringComparer.OrdinalIgnoreCase)
        {
            // Shut down 2026-12-11, including the dated snapshots.
            "gpt-5", "gpt-5-2025-08-07",
            "gpt-5-mini", "gpt-5-mini-2025-08-07",
            "gpt-5-nano", "gpt-5-nano-2025-08-07",
            "gpt-5-pro", "gpt-5-pro-2025-10-06",
            "o3", "o3-2025-04-16",
            "o3-pro", "o3-pro-2025-06-10",
            "gpt-4.1-nano", "gpt-4.1-nano-2025-04-14",          // shut down 2026-10-23
            "gpt-5-chat-latest", "gpt-5.1-chat-latest",         // shut down 2026-07-23
            "gpt-5.2-chat-latest", "gpt-5.3-chat-latest",       // shut down 2026-08-10
        };

        public static string ResolveModel(string? model, string? url)
        {
            if (string.IsNullOrWhiteSpace(model))
            {
                return DefaultModel;
            }

            // Custom servers may serve retired IDs, Responses-only models or open weights (#12078).
            if ((RetiredModels.Contains(model) || model.EndsWith("-pro", StringComparison.OrdinalIgnoreCase) ||
                 model.StartsWith("gpt-oss", StringComparison.OrdinalIgnoreCase)) &&
                AutoTranslateUrl.UsesDefaultHost(url, DefaultUrl))
            {
                return DefaultModel;
            }

            return model;
        }

        public static string RemovePreamble(string original, string input)
        {
            var translation = input;
            var indexOfStartThink = translation.IndexOf("<think>");
            var indexOfEndThink = translation.IndexOf("</think>");
            if (indexOfStartThink >= 0)
            {
                if (indexOfEndThink > indexOfStartThink)
                {
                    translation = translation.Remove(indexOfStartThink, indexOfEndThink - indexOfStartThink + 8).Trim();
                }
                else
                {
                    // The model started reasoning but the response was cut off (hit its token
                    // budget) before closing the tag, so everything after "<think>" is raw
                    // internal monologue, not a translation. Empty triggers the caller's
                    // retry-on-no-progress logic (DoAutoTranslate) instead of shipping it.
                    return string.Empty;
                }
            }

            // The colon guard has to be applied to the text left AFTER the think block is removed.
            // It used to be "&&"-ed with "there is no <think>", so a reasoning model's answer
            // skipped it entirely and PreambleRegex ate the real translation up to its first colon
            // ("Anmerkung: Das ist wichtig." -> "this is important.").
            if (original.Contains(':'))
            {
                return translation;
            }

            var match = PreambleRegex.Match(translation);
            if (match.Success)
            {
                var result = translation.Remove(match.Index, match.Value.Length);
                return result.Trim();
            }

            return translation;
        }

        /// <summary>
        /// Endpoint used when the url in settings is only the service base - see <see cref="AutoTranslateUrl"/>.
        /// </summary>
        public const string DefaultUrl = "https://api.openai.com/v1/chat/completions";

        public void Initialize()
        {
            _httpClient?.Dispose();
            _httpClient = HttpClientFactoryWithProxy.CreateHttpClientWithProxy();
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Content-Type", "application/json");
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("accept", "application/json");
            _httpClient.BaseAddress = new Uri(AutoTranslateUrl.Complete(Configuration.Settings.Tools.ChatGptUrl, DefaultUrl));
            _httpClient.Timeout = TimeSpan.FromMinutes(15);

            if (!string.IsNullOrEmpty(Configuration.Settings.Tools.ChatGptApiKey))
            {
                _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " + Configuration.Settings.Tools.ChatGptApiKey);
            }
        }

        public List<TranslationPair> GetSupportedSourceLanguages()
        {
            return ListLanguages();
        }

        public List<TranslationPair> GetSupportedTargetLanguages()
        {
            return ListLanguages();
        }

        internal sealed record Cue(
            [property: JsonPropertyName("id")] int Id,
            [property: JsonPropertyName("text")] string Text);

        // The default encoder writes every non-ASCII character and <, >, &, ' as \uXXXX, which
        // the prompt then carries as literal escapes: the model read "g\u00E5r" instead of "går",
        // and the batch size check counted up to six bytes per character.
        private static readonly JsonSerializerOptions CueJsonOptions = new()
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        internal static string SerializeCues(IReadOnlyList<Cue> cues) => JsonSerializer.Serialize(cues, CueJsonOptions);

        internal static int GetSerializedCuesByteCount(IReadOnlyList<Cue> cues) =>
            JsonSerializer.SerializeToUtf8Bytes(cues, CueJsonOptions).Length;

        private static readonly JsonSerializerOptions CueReplyJsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        /// <summary>
        /// The cue array from a batch reply. Models often wrap it in a ```json fence or put a line
        /// before or after it despite "return only a JSON array"; a plain parse then failed, and every such
        /// reply cost the halving retries (20, 10, 5, 2 cues) before single-line mode. Null when no
        /// array can be read.
        /// </summary>
        internal static Cue[]? ParseCueReply(string? reply)
        {
            if (string.IsNullOrWhiteSpace(reply))
            {
                return null;
            }

            // From the first '[' to the last ']': drops a fence, a preamble line or a closing remark.
            var start = reply.IndexOf('[');
            var end = reply.LastIndexOf(']');
            if (start < 0 || end <= start)
            {
                return null;
            }

            var text = reply.Substring(start, end - start + 1);

            try
            {
                return JsonSerializer.Deserialize<Cue[]>(text, CueReplyJsonOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        internal virtual async Task<Dictionary<int, string>?> TranslateCues(
            IReadOnlyList<Cue> cues, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            const string batchInstructions = "Translate the following subtitle cues together for context. " +
                "Return only a JSON array with one object per input cue, each with the same integer id and a text string. " +
                "Translate only the dialogue belonging to each cue. Never move text between cues or combine cues.";
            var reply = await RequestTranslation(SerializeCues(cues), sourceLanguageCode, targetLanguageCode,
                cancellationToken, batchInstructions);
            var translated = ParseCueReply(reply);
            if (translated == null || translated.Length != cues.Count)
            {
                return null;
            }

            var expected = cues.Select(cue => cue.Id).ToHashSet();
            var results = new Dictionary<int, string>();
            foreach (var cue in translated)
            {
                if (cue == null || string.IsNullOrWhiteSpace(cue.Text) ||
                    !expected.Remove(cue.Id) || !results.TryAdd(cue.Id, FixNewLines(cue.Text.Trim())))
                {
                    return null;
                }
            }

            return results;
        }

        public async Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            var outputText = await RequestTranslation(text, sourceLanguageCode, targetLanguageCode, cancellationToken);
            if (outputText.StartsWith('"') && outputText.EndsWith('"') && !text.StartsWith('"'))
            {
                outputText = outputText.Trim('"').Trim();
            }

            outputText = FixNewLines(outputText);
            outputText = RemovePreamble(text, outputText);
            outputText = DecodeUnicodeEscapes(outputText);
            return outputText.Trim();
        }

        private async Task<string> RequestTranslation(string text, string sourceLanguageCode, string targetLanguageCode,
            CancellationToken cancellationToken, string? batchInstructions = null)
        {
            var model = ResolveModel(Configuration.Settings.Tools.ChatGptModel, Configuration.Settings.Tools.ChatGptUrl);
            Configuration.Settings.Tools.ChatGptModel = model;

            if (string.IsNullOrEmpty(Configuration.Settings.Tools.ChatGptPrompt))
            {
                Configuration.Settings.Tools.ChatGptPrompt = new ToolsSettings().ChatGptPrompt;
            }
            var prompt = string.Format(Configuration.Settings.Tools.ChatGptPrompt, sourceLanguageCode, targetLanguageCode);
            if (batchInstructions != null)
            {
                prompt += "\n\n" + batchInstructions;
            }

            var input = "{\"model\": \"" + Json.EncodeJsonText(model) + "\",\"messages\": [{ \"role\": \"user\", \"content\": \"" + Json.EncodeJsonText(prompt) + "\\n\\n" + Json.EncodeJsonText(text.Trim()) + "\" }]}";

            var content = new StringContent(input, Encoding.UTF8);
            content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json");
            var result = await TransientHttpRetry.SendAsync(Name, requestToken => _httpClient.PostAsync(string.Empty, content, requestToken), cancellationToken);
            var bytes = await result.Content.ReadAsByteArrayAsync(cancellationToken);
            var json = Encoding.UTF8.GetString(bytes).Trim();

            if (!result.IsSuccessStatusCode)
            {
                Error = json;
                SeLogger.Error("ChatGptTranslate failed calling API: Status code=" + result.StatusCode + Environment.NewLine + json);
            }

            result.EnsureSuccessStatusCode();

            if (batchInstructions != null)
            {
                try
                {
                    using var response = JsonDocument.Parse(json);
                    return response.RootElement.GetProperty("choices")[0].GetProperty("message")
                        .GetProperty("content").GetString()?.Trim() ?? string.Empty;
                }
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
                {
                    return string.Empty;
                }
            }

            var parser = new SeJsonParser();
            var resultText = parser.GetFirstObject(json, "content");
            if (resultText == null)
            {
                return string.Empty;
            }

            return Json.DecodeJsonText(resultText).Trim();
        }

        public static List<TranslationPair> ListLanguages()
        {
            return new List<TranslationPair>
            {
                MakePair("Abkhaz", "ab"),
                MakePair("Acehnese", "ace"),
                MakePair("Acholi", "ach"),
                MakePair("Afar", "aa"),
                MakePair("Afrikaans", "af"),
                MakePair("Ahirani", "ahr"),
                MakePair("Albanian", "sq"),
                MakePair("Alur", "alz"),
                MakePair("Amharic", "am"),
                MakePair("Arabic", "ar"),
                MakePair("Armenian", "hy"),
                MakePair("Assamese", "as"),
                MakePair("Assyrian Neo-Aramaic", "aii"),
                MakePair("Avar", "av"),
                MakePair("Awadhi", "awa"),
                MakePair("Azerbaijani", "az"),
                MakePair("Aymara", "ay"),
                MakePair("Badaga", "bfq"),
                MakePair("Bagheli", "bfy"),
                MakePair("Bagri", "bgq"),
                MakePair("Balinese", "ban"),
                MakePair("Baluchi", "bal"),
                MakePair("Bambara", "bm"),
                MakePair("Banjar", "bjn"),
                MakePair("Banjar (Arabic script)", "bjn-Arab"),
                MakePair("Baoulé", "bci"),
                MakePair("Bashkir", "ba"),
                MakePair("Basque", "eu"),
                MakePair("Batak Karo", "btx"),
                MakePair("Batak Simalungun", "bts"),
                MakePair("Batak Toba", "bbc"),
                MakePair("Belarusian", "be"),
                MakePair("Bemba (Zambia)", "bem"),
                MakePair("Bengali", "bn"),
                MakePair("Betawi", "bew"),
                MakePair("Bhojpuri", "bho"),
                MakePair("Bikol", "bik"),
                MakePair("Bodo (India)", "brx"),
                MakePair("Bosnian", "bs"),
                MakePair("Braj", "bra"),
                MakePair("Brazilian Portuguese", "pt-BR"),
                MakePair("Breton", "br"),
                MakePair("Buginese", "bug"),
                MakePair("Bulgarian", "bg"),
                MakePair("Bundeli", "bns"),
                MakePair("Buryat", "bua"),
                MakePair("Cantonese", "yue"),
                MakePair("Catalan", "ca"),
                MakePair("Cebuano", "ceb"),
                MakePair("Central Kurdish (Sorani)", "ckb"),
                MakePair("Chakma (Latin script)", "ccp-Latn"),
                MakePair("Chamorro", "ch"),
                MakePair("Chechen", "ce"),
                MakePair("Chhattisgarhi", "hne"),
                MakePair("Chichewa", "ny"),
                MakePair("Chinese (Simplified)", "zh-CN"),
                MakePair("Chinese (Traditional)", "zh-Hant"),
                MakePair("Chittagonian", "ctg"),
                MakePair("Chuukese", "chk"),
                MakePair("Chuvash", "cv"),
                MakePair("Corsican", "co"),
                MakePair("Crimean Tatar", "crh"),
                MakePair("Crimean Tatar (Latin script)", "crh-Latn"),
                MakePair("Croatian", "hr"),
                MakePair("Czech", "cs"),
                MakePair("Danish", "da"),
                MakePair("Dari", "fa-AF"),
                MakePair("Dhivehi", "dv"),
                MakePair("Dhundari", "dhd"),
                MakePair("Dinka", "din"),
                MakePair("Dogri", "doi"),
                MakePair("Dombe", "dov"),
                MakePair("Dutch", "nl"),
                MakePair("Dyula", "dyu"),
                MakePair("Dzongkha", "dz"),
                MakePair("East Circassian", "kbd"),
                MakePair("Eastern Huasteca Nahuatl", "nhe"),
                MakePair("Efik", "efi"),
                MakePair("Egyptian Arabic", "arz"),
                MakePair("English", "en"),
                MakePair("Esperanto", "eo"),
                MakePair("Estonian", "et"),
                MakePair("Ewe", "ee"),
                MakePair("Faroese", "fo"),
                MakePair("Fijian", "fj"),
                MakePair("Filipino", "tl"),
                MakePair("Finnish", "fi"),
                MakePair("Fon", "fon"),
                MakePair("French", "fr"),
                MakePair("Frisian", "fy"),
                MakePair("Friulian", "fur"),
                MakePair("Fulani", "ff"),
                MakePair("Ga", "gaa"),
                MakePair("Galician", "gl"),
                MakePair("Garo (Latin script)", "grt-Latn"),
                MakePair("Georgian", "ka"),
                MakePair("German", "de"),
                MakePair("Goan Konkani", "gom"),
                MakePair("Greek", "el"),
                MakePair("Guarani", "gn"),
                MakePair("Gujarati", "gu"),
                MakePair("Haitian Creole", "ht"),
                MakePair("Hakha Chin", "cnh"),
                MakePair("Haryanvi", "bgc"),
                MakePair("Hausa", "ha"),
                MakePair("Hawaiian", "haw"),
                MakePair("Hebrew", "he"),
                MakePair("Hiligaynon", "hil"),
                MakePair("Hindi", "hi"),
                MakePair("Hmong", "hmn"),
                MakePair("Ho (Warang Chiti script)", "hoc-Wara"),
                MakePair("Hungarian", "hu"),
                MakePair("Hunsrik", "hrx"),
                MakePair("Iban", "iba"),
                MakePair("Icelandic", "is"),
                MakePair("Igbo", "ig"),
                MakePair("Ilocano", "ilo"),
                MakePair("Indonesian", "id"),
                MakePair("Inuktut (Syllabics)", "iu"),
                MakePair("Irish", "ga"),
                MakePair("Isoko", "iso"),
                MakePair("Italian", "it"),
                MakePair("Jamaican Patois", "jam"),
                MakePair("Japanese", "ja"),
                MakePair("Javanese", "jv"),
                MakePair("Jingpo", "kac"),
                MakePair("K'iche'", "quc"),
                MakePair("Kalaallisut", "kl"),
                MakePair("Kannada", "kn"),
                MakePair("Kangri", "xnr"),
                MakePair("Kanuri", "kr"),
                MakePair("Kapampangan", "pam"),
                MakePair("Karakalpak", "kaa"),
                MakePair("Kashmiri", "ks"),
                MakePair("Kashmiri (Devanagari script)", "ks-Deva"),
                MakePair("Kazakh", "kk"),
                MakePair("Kedah Malay", "meo"),
                MakePair("Khasi", "kha"),
                MakePair("Khmer", "km"),
                MakePair("Kiga", "cgg"),
                MakePair("Kikuyu", "ki"),
                MakePair("Kiluba", "lu"),
                MakePair("Kinyarwanda", "rw"),
                MakePair("Kituba", "ktu"),
                MakePair("Kokborok", "trp"),
                MakePair("Komi", "kv"),
                MakePair("Kongo", "kg"),
                MakePair("Korean", "ko"),
                MakePair("Krio", "kri"),
                MakePair("Kumaoni", "kfy"),
                MakePair("Kurdish", "ku"),
                MakePair("Kurukh", "kru"),
                MakePair("Kyrgyz", "ky"),
                MakePair("Lahnda Punjabi (Pakistan)", "pa-Arab"),
                MakePair("Lao", "lo"),
                MakePair("Latgalian", "ltg"),
                MakePair("Latin", "la"),
                MakePair("Latvian", "lv"),
                MakePair("Lepcha", "lep"),
                MakePair("Libyan Arabic", "ayl"),
                MakePair("Ligurian", "lij"),
                MakePair("Limbu", "lif-Limb"),
                MakePair("Limburgish", "li"),
                MakePair("Lingala", "ln"),
                MakePair("Lithuanian", "lt"),
                MakePair("Lombard", "lmo"),
                MakePair("Luganda", "lg"),
                MakePair("Luo", "luo"),
                MakePair("Luxembourgish", "lb"),
                MakePair("Macedonian", "mk"),
                MakePair("Madurese", "mad"),
                MakePair("Magahi", "mag"),
                MakePair("Maithili", "mai"),
                MakePair("Makassar", "mak"),
                MakePair("Malagasy", "mg"),
                MakePair("Malay", "ms"),
                MakePair("Malay (Jawi Script)", "ms-Arab"),
                MakePair("Malayalam", "ml"),
                MakePair("Maltese", "mt"),
                MakePair("Mam", "mam"),
                MakePair("Mandeali", "mjl"),
                MakePair("Manx", "gv"),
                MakePair("Maori", "mi"),
                MakePair("Mapudungun", "arn"),
                MakePair("Marathi", "mr"),
                MakePair("Marshallese", "mh"),
                MakePair("Marwari", "mwr"),
                MakePair("Mauritian Creole", "mfe"),
                MakePair("Meadow Mari", "chm"),
                MakePair("Meiteilon (Manipuri)", "mni-Mtei"),
                MakePair("Mewari", "mtr"),
                MakePair("Min Nan", "nan"),
                MakePair("Minang", "min"),
                MakePair("Mizo", "lus"),
                MakePair("Mongolian", "mn"),
                MakePair("Montenegrin", "cnr"),
                MakePair("Moore", "mos"),
                MakePair("Moroccan Arabic", "ar-MA"),
                MakePair("Mundari (Devanagari script)", "unr-Deva"),
                MakePair("Myanmar (Burmese)", "my"),
                MakePair("Navajo", "nv"),
                MakePair("Ndau", "ndc-ZW"),
                MakePair("Nepalbhasa (Newari)", "new"),
                MakePair("Nepali", "ne"),
                MakePair("Nigerian Pidgin", "pcm"),
                MakePair("Nimadi", "noe"),
                MakePair("NKo", "bm-Nkoo"),
                MakePair("North Levantine Arabic", "apc"),
                MakePair("North Ndebele", "nd"),
                MakePair("Northern Sami", "se"),
                MakePair("Norwegian", "no"),
                MakePair("Nuer", "nus"),
                MakePair("Occitan", "oc"),
                MakePair("Oriya", "or"),
                MakePair("Oromo", "om"),
                MakePair("Ossetian", "os"),
                MakePair("Pangasinan", "pag"),
                MakePair("Papiamento", "pap"),
                MakePair("Pashto", "ps"),
                MakePair("Persian", "fa"),
                MakePair("Polish", "pl"),
                MakePair("Portuguese", "pt"),
                MakePair("Punjabi", "pa"),
                MakePair("Q'eqchi'", "kek"),
                MakePair("Quechua", "qu"),
                MakePair("Rajasthani", "raj"),
                MakePair("Rohingya (Latin script)", "rhg-Latn"),
                MakePair("Romani", "rom"),
                MakePair("Romanian", "ro"),
                MakePair("Rundi", "rn"),
                MakePair("Russian", "ru"),
                MakePair("Sambalpuri", "spv"),
                MakePair("Samoan", "sm"),
                MakePair("Sango", "sg"),
                MakePair("Sanskrit", "sa"),
                MakePair("Santali", "sat-Latn"),
                MakePair("Saraiki", "skr"),
                MakePair("Scottish Gaelic", "gd"),
                MakePair("Sepedi", "nso"),
                MakePair("Serbian", "sr"),
                MakePair("Sesotho", "st"),
                MakePair("Seychellois Creole", "crs"),
                MakePair("Shan", "shn"),
                MakePair("Sherpa (Tibetan script)", "xsr-Tibt"),
                MakePair("Shina", "scl"),
                MakePair("Shona", "sn"),
                MakePair("Sicilian", "scn"),
                MakePair("Silesian", "szl"),
                MakePair("Sindhi", "sd"),
                MakePair("Sindhi (Devanagari script)", "sd-Deva"),
                MakePair("Sinhala", "si"),
                MakePair("Slovak", "sk"),
                MakePair("Slovenian", "sl"),
                MakePair("Somali", "so"),
                MakePair("South Ndebele", "nr"),
                MakePair("Spanish", "es"),
                MakePair("Spanish (Latin America)", "es-419"),
                MakePair("Sudanese Arabic", "apd"),
                MakePair("Sundanese", "su"),
                MakePair("Surgujia", "sgj"),
                MakePair("Surjapuri", "sjp"),
                MakePair("Susu", "sus"),
                MakePair("Swahili", "sw"),
                MakePair("Swati", "ss"),
                MakePair("Swedish", "sv"),
                MakePair("Sylheti", "syl"),
                MakePair("Tahitian", "ty"),
                MakePair("Tajik", "tg"),
                MakePair("Tamazight (Latin Script)", "ber-Latn"),
                MakePair("Tamazight (Tifinagh Script)", "ber"),
                MakePair("Tamil", "ta"),
                MakePair("Tatar", "tt"),
                MakePair("Telugu", "te"),
                MakePair("Tetum", "tet"),
                MakePair("Thai", "th"),
                MakePair("Tibetan", "bo"),
                MakePair("Tigrinya", "ti"),
                MakePair("Tiv", "tiv"),
                MakePair("Tok Pisin", "tpi"),
                MakePair("Tonga", "to"),
                MakePair("Tsonga", "ts"),
                MakePair("Tswana", "tn"),
                MakePair("Tulu", "tcy"),
                MakePair("Tumbuka", "tum"),
                MakePair("Tunisian Arabic", "aeb"),
                MakePair("Turkish", "tr"),
                MakePair("Turkmen", "tk"),
                MakePair("Tuvan", "tyv"),
                MakePair("Twi", "ak"),
                MakePair("Udmurt", "udm"),
                MakePair("Ukrainian", "uk"),
                MakePair("Urdu", "ur"),
                MakePair("Uyghur", "ug"),
                MakePair("Uzbek", "uz"),
                MakePair("Venda", "ve"),
                MakePair("Venetian", "vec"),
                MakePair("Vietnamese", "vi"),
                MakePair("Wagdi", "wbr"),
                MakePair("Waray", "war"),
                MakePair("Welsh", "cy"),
                MakePair("West Circassian", "ady"),
                MakePair("Wolof", "wo"),
                MakePair("Wu Chinese", "wuu"),
                MakePair("Xhosa", "xh"),
                MakePair("Yakut", "sah"),
                MakePair("Yiddish", "yi"),
                MakePair("Yoruba", "yo"),
                MakePair("Yucatec Maya", "yua"),
                MakePair("Zapotec", "zap"),
                MakePair("Zulu", "zu"),
            };
        }

        private static TranslationPair MakePair(string nameCode, string twoLetter)
        {
            return new TranslationPair(nameCode, nameCode, twoLetter);
        }

        internal static string DecodeUnicodeEscapes(string input)
        {
            try
            {
                return UnicodeRegex.Replace(input, match =>
                 char.ConvertFromUtf32(int.Parse(match.Groups[1].Value, System.Globalization.NumberStyles.HexNumber)));
            }
            catch
            {
                return input;
            }
        }

        internal static string FixNewLines(string outputText)
        {
            outputText = BrTagRegex.Replace(outputText, Environment.NewLine);
            outputText = outputText.Replace(Environment.NewLine + Environment.NewLine, Environment.NewLine);
            return outputText.Trim();
        }

        public void Dispose()
        {
            _httpClient?.Dispose();
        }
    }
}
