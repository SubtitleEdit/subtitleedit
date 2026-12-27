namespace Nikse.SubtitleEdit.UiLogic.RemoveTextForHearingImpaired;

public class InterjectionList
{
    public List<string> Interjections { get; set; } = new();
    public List<string> SkipStartList { get; set; } = new();
}

/// <summary>
/// The built-in interjections per language, shared by the UI (which adds the user's changes on
/// top) and seconv.
/// </summary>
public static class DefaultInterjections
{
    /// <summary>
    /// The built-in list for a detected language, or null when there is none. Language detection
    /// reports Norwegian as "no", while the list is keyed by the Bokmål code "nb".
    /// </summary>
    public static InterjectionList? Find(string? languageCode)
    {
        return All.GetValueOrDefault(languageCode == "no" ? "nb" : languageCode ?? string.Empty);
    }

    // Seeded from the SE4 Dictionaries/<lang>_interjections_se.xml files.
    public static readonly IReadOnlyDictionary<string, InterjectionList> All =
        new Dictionary<string, InterjectionList>
        {
            ["da"] = new InterjectionList
            {
                Interjections =
                [
                    "Æh", "Æhh", "Æhhh", "Ah", "Ahem", "Ahh", "Ahhh", "Ahhhh", "Eh", "Ehh", "Ehhh", "Erm",
                    "Gah", "Hm", "Hmm", "Hmmm", "Huh", "Mm", "Mmm", "Mmmm", "Oh", "Øh", "Ohh", "Øhh", "Ohhh",
                    "Øhhh", "Ow", "Oww", "Owww", "Ugh", "Ughh", "Uh", "Uhh", "Uhhh", "Whew",
                ],
            },
            ["de"] = new InterjectionList
            {
                Interjections =
                [
                    "Ach", "Ah", "Ahh", "Ahhh", "Aha", "Äh", "Ähh", "Ähhh", "Ähm", "Ähmm", "Au", "Aua",
                    "Autsch", "Bäh", "Boah", "Hä", "Hm", "Hmm", "Hmmm", "Hoppla", "Huch", "Hui", "Igitt",
                    "Mhm", "Mmh", "Nanu", "Oh", "Ohh", "Ohhh", "Oha", "Oje", "Pff", "Pfft", "Puh", "Tja",
                    "Uff", "Ups", "Wow",
                ],
            },
            ["en"] = new InterjectionList
            {
                Interjections =
                [
                    "Ah", "Ahem", "Ahh", "Ahhh", "Ahhhh", "Eh", "Ehh", "Ehhh", "Er", "Erm", "Gah", "Gee",
                    "Hm", "Hmm", "Hmmm", "Huh", "Mm", "Mmm", "Mmmm", "Oh", "Ohh", "Ohhh", "Ouch", "Ow", "Oww",
                    "Owww", "Phew", "Ugh", "Ughh", "Uh", "Uh-huh", "Uhh", "Uhhh", "Whew", "Whoa",
                ],
            },
            ["es"] = new InterjectionList
            {
                Interjections =
                [
                    "Ah", "Ahh", "Ahhh", "Ahhhh", "Ajá", "Ay", "Bah", "Bam", "Buah", "Buh", "Caray", "Chist",
                    "Ea", "Eah", "Eh", "Ehh", "Ehhh", "Epa", "Ey", "Fiu", "Guao", "Guau", "Guay", "Hm", "Hmm",
                    "Hmmm", "Ja", "Mm", "Mmm", "Mmmm", "Oh", "Ohh", "Ohhh", "Pah", "Páh", "Puaj", "Puf",
                    "Pum", "Shh", "Shhh", "Tch", "Tchk", "Uf", "Ufa", "Uff", "Ugh", "Ughh", "Uh", "Uhh",
                    "Uhhh", "Ujum", "Um", "Ups", "Uy", "Zas", "Zás", "Zaz",
                ],
            },
            ["et"] = new InterjectionList
            {
                Interjections =
                [
                    "Dr", "Dr.", "Hr", "Hr.", "Pr,", "Pr.", "dr,", "dr.", "hr,", "hr.", "pr", "pr.",
                ],
            },
            ["fr"] = new InterjectionList
            {
                Interjections =
                [
                    "Ah", "Chut", "Eh", "Euh", "Han-han", "Ho", "Hum-hum", "Hum", "Hé", "Oh-oh", "Oh", "Ouf",
                    "Ouh", "Ouille", "Oups", "Whoa", "Wouah", "Wow",
                ],
                SkipStartList =
                [
                    "Ah bon",
                ],
            },
            ["it"] = new InterjectionList
            {
                Interjections =
                [
                    "Ah", "Ahh", "Ahhh", "Ahi", "Ahia", "Bah", "Beh", "Boh", "Eh", "Ehh", "Ehi", "Ehm",
                    "Ehmm", "Mah", "Mm", "Mmm", "Mmmm", "Oh", "Ohh", "Ohhh", "Ohi", "Ops", "Puah", "Puh",
                    "Toh", "Uff", "Uffa", "Uh", "Uhh", "Uhm", "Uhmm", "Wow",
                ],
            },
            ["nb"] = new InterjectionList
            {
                Interjections =
                [
                    "Ah", "Ahh", "Ahhh", "Au", "Aua", "Eh", "Ehh", "Fy", "Hm", "Hmm", "Hmmm", "Hoppsann",
                    "Huff", "Huh", "Hæ", "Mm", "Mmm", "Oh", "Ohh", "Ohhh", "Oho", "Oi", "Oisann", "Pff",
                    "Puh", "Uff", "Uffda", "Uh", "Wow", "Æsj", "Øh", "Øhh",
                ],
            },
            ["nl"] = new InterjectionList
            {
                Interjections =
                [
                    "Ah", "Ahh", "Ahhh", "Aha", "Au", "Auw", "Bah", "Eh", "Ehh", "Ehm", "Ehmm", "Hé", "Hm",
                    "Hmm", "Hmmm", "Hoera", "Hoppa", "Huh", "Jakkes", "Mm", "Mmm", "Oei", "Oeps", "Oh", "Ohh",
                    "Ohhh", "Oho", "Pff", "Pfft", "Poeh", "Sst", "Tja", "Uh", "Uhh", "Uhm", "Uhmm", "Wauw",
                    "Wow",
                ],
            },
            ["pl"] = new InterjectionList
            {
                Interjections =
                [
                    "Ach", "Adieu", "Aha", "Aj", "Aloha", "Apage", "Bach", "Bam", "Banzai", "Basta", "Be",
                    "Bęc", "Biada", "Blech", "Brr", "Brzęk", "Brzdęk", "Buch", "Bzz", "Cap", "Ciach", "Chlup",
                    "Cholera", "Choroba", "Ech", "Ej", "Ejże", "Fe", "Frr", "Fu", "Fuj", "Ha", "halo", "hau",
                    "Hej", "Ho", "Hola", "Hop", "Huzia", "Hyc", "Jazda", "Jejku", "Juhu", "Kap", "Klo",
                    "Kukuryku", "Kurczę", "Kurde", "Ło", "Mee", "Miau", "Mniam", "Nie", "Och", "Oho", "Oj",
                    "Ojej", "O rety", "O żesz", "Prast", "Precz", "Prr", "Psiajucha", "Psiakrew", "Pst",
                    "Sio", "Skrzyp", "Smyk", "Szur", "Tak", "Trzask", "Uff", "Uwaga", "Wara", "Wio", "Won",
                ],
            },
            ["sv"] = new InterjectionList
            {
                Interjections =
                [
                    "Ah", "Ahh", "Ahhh", "Aha", "Aj", "Aja", "Attans", "Eh", "Ehh", "Fy", "Hm", "Hmm", "Hmmm",
                    "Hoppsan", "Huh", "Mm", "Mmm", "Oh", "Ohh", "Ohhh", "Oho", "Oj", "Ojdå", "Pff", "Puh",
                    "Uh", "Usch", "Wow", "Äsch", "Öh", "Öhh",
                ],
            },
        };
}
