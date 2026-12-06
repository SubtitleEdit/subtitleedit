using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.Common
{
    /// <summary>
    /// Tells Brazilian Portuguese (pt-BR) from European Portuguese (pt-PT) once the language
    /// detection has said "pt". It counts words, spellings and grammar that only one of the two
    /// uses: "ônibus"/"autocarro", "econômico"/"económico", "estou falando"/"estou a falar",
    /// a sentence starting with "Me"/"Te" (Brazil only), and so on (#16699).
    /// </summary>
    public static class PortugueseRegionDetector
    {
        public const string Brazil = "BR";
        public const string Portugal = "PT";

        // A region needs at least this many hits, and twice as many as the other region, so a
        // stray word ("facto" in a Brazilian subtitle) does not decide it.
        private const int MinimumScore = 3;

        private static readonly HashSet<string> BrazilWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // vocabulary
            "ônibus", "trem", "trens", "celular", "celulares", "banheiro", "banheiros", "tchau", "garoto", "garotos",
            "garota", "garotas", "moleque", "geladeira", "sorvete", "xícara", "suco", "usuário", "usuários",
            "registro", "caminhão", "grana", "bacana", "galera", "cadê",
            // spelling: ô/ê where Portugal writes ó/é, and no silent c/p
            "econômico", "econômica", "fenômeno", "gênero", "tênis", "antônio", "bebê", "bebês", "cômodo",
            "acadêmico", "quilômetro", "quilômetros", "polêmica", "polêmico", "cômico", "atômico", "anônimo",
            "anônima", "neurônio", "telefônico", "eletrônico", "eletrônica", "gênio", "prêmio", "prêmios",
            "fato", "fatos", "contato", "contatos", "seção",
        };

        private static readonly HashSet<string> PortugalWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // vocabulary
            "autocarro", "autocarros", "comboio", "comboios", "telemóvel", "telemóveis", "rapariga", "raparigas",
            "miúdo", "miúdos", "miúda", "miúdas", "fixe", "equipa", "equipas", "frigorífico", "sumo", "chávena",
            "utilizador", "utilizadores", "registo", "camião", "bué", "connosco",
            // spelling: ó/é where Brazil writes ô/ê, and the c/p kept before AO90
            "económico", "económica", "fenómeno", "género", "ténis", "antónio", "bebé", "bebés", "cómodo",
            "académico", "quilómetro", "quilómetros", "polémica", "polémico", "cómico", "atómico", "anónimo",
            "anónima", "neurónio", "telefónico", "electrónico", "electrónica", "génio", "prémio", "prémios",
            "facto", "factos", "contacto", "contactos", "secção", "detective",
            "óptimo", "óptima", "acção", "acções", "direcção", "actual", "actualmente", "exacto", "exactamente",
        };

        // "estou falando" (Brazil) vs "estou a falar" (Portugal)
        private static readonly Regex BrazilProgressive = new Regex(
            @"\b(estou|está|estás|estamos|estão|estava|estavas|estávamos|estavam|esteve|ficou|fica|continua)\s+\p{L}+ndo\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PortugalProgressive = new Regex(
            @"\b(estou|está|estás|estamos|estão|estava|estavas|estávamos|estavam|esteve|ando|anda|andas|andam|ficou|fica|continua)\s+a\s+\p{L}+(ar|er|ir|or)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Brazil starts a sentence with the pronoun ("Me diga"); Portugal never does ("Diga-me").
        private static readonly Regex BrazilProclisis = new Regex(
            @"(^-?\s*|[.!?…]\s+)(Me|Te|Lhe)\s+\p{Ll}",
            RegexOptions.Multiline | RegexOptions.Compiled);

        /// <summary>
        /// "BR", "PT", or null when the text does not clearly show either.
        /// </summary>
        public static string Detect(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            var brazil = BrazilProgressive.Matches(text).Count + BrazilProclisis.Matches(text).Count;
            var portugal = PortugalProgressive.Matches(text).Count;
            foreach (Match word in Regex.Matches(text, @"\p{L}+"))
            {
                if (BrazilWords.Contains(word.Value))
                {
                    brazil++;
                }
                else if (PortugalWords.Contains(word.Value))
                {
                    portugal++;
                }
            }

            if (brazil >= MinimumScore && brazil >= portugal * 2)
            {
                return Brazil;
            }

            if (portugal >= MinimumScore && portugal >= brazil * 2)
            {
                return Portugal;
            }

            return null;
        }
    }
}
