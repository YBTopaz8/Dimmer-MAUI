


using System.Text.RegularExpressions;

namespace Dimmer.DimmerSearch.TQL;

public static class NaturalLanguageProcessor
{
    private const string Value = @"(""(?:\\.|[^""\\])*""|\S+)";

    private static readonly Dictionary<string, string> _normalizers = new(StringComparer.OrdinalIgnoreCase)
    {
        // Comparators
        { "longer than", ">" }, { "more than", ">" }, { "over", ">" }, { "greater than", ">" },
        { "shorter than", "<" }, { "less than", "<" }, { "under", "<" },
        { "at least", ">=" }, { "up to", "<=" }, { "exactly", "=" },

        // Time Units
        { "minutes", "m" }, { "minute", "m" }, { "mins", "m" }, { "min", "m" },
        { "seconds", "s" }, { "second", "s" }, { "secs", "s" }, { "sec", "s" },
        { "hours", "h" }, { "hour", "h" }, { "hrs", "h" }, { "hr", "h" },

        // Date Slang
        { "in the last", "last" }, { "in the past", "last" }, { "over the last", "last" },

        // Clean up common possession
        { "'s music", " music" }, { "'s songs", " songs" }
    };

    private static readonly (Regex Pattern, string Replacement)[] _rules =
    {
        // --- Artists, Albums, Genres ---
        (new Regex($@"(?:songs by|music from|music by|artist is|tracks by|made by) {Value}", RegexOptions.IgnoreCase), @"artist:$1"),
        (new Regex($@"(?:in album|on album|from the album|album is) {Value}", RegexOptions.IgnoreCase), @"album:$1"),
        (new Regex($@"(?:of genre|genre is|style is) {Value}", RegexOptions.IgnoreCase), @"genre:$1"),

        // --- Ratings & Plays (MUST run BEFORE generic duration rule!) ---
        (new Regex(@"(?<![a-zA-Z0-9_]:)(>|<|>=|<=|=)?\s*(\d+)\s*(?:stars?|rating)\b", RegexOptions.IgnoreCase), "rate:$1$2"),
        (new Regex(@"\brated\s*(>|<|>=|<=|=)?\s*(\d+)\b", RegexOptions.IgnoreCase), "rate:$1$2"),
        (new Regex(@"\b(?:played|listened to)\s*(>|<|>=|<=|=)\s*(\d+)\s*times?\b", RegexOptions.IgnoreCase), "plays:$1$2"),
        (new Regex(@"\bwith\s*(>|<|>=|<=|=)\s*(\d+)\s*plays\b", RegexOptions.IgnoreCase), "plays:$1$2"),

        // --- Durations (Guarded so existing field:>val TQL is never rewritten) ---
        (new Regex(@"(?<![a-zA-Z0-9_]:)(>|<|>=|<=|=)\s*(\d+(?::\d+)?)\s*([smh]?)\b", RegexOptions.IgnoreCase), "len:$1$2$3"),

        // --- Dates (Relative & Time Ago) ---
        (new Regex(@"\b(added|played) tonight\b", RegexOptions.IgnoreCase), "$1:evening"),
        (new Regex(@"\b(added|played) (today|yesterday|this week|last week|this month|last month)\b", RegexOptions.IgnoreCase), "$1:$2"),
        (new Regex(@"\b(added|played) last (\d+)\s*([dwmy])\w*\b", RegexOptions.IgnoreCase), "$1:ago(\"$2$3\")"),

        // --- Booleans ---
        (new Regex(@"\b(?:favorite songs|my favorites|my favs?|loved songs)\b", RegexOptions.IgnoreCase), "fav:true"),
        (new Regex(@"\b(?:has lyrics|have lyrics|with lyrics)\b", RegexOptions.IgnoreCase), "haslyrics:true"),
        (new Regex(@"\b(?:no lyrics|without lyrics|instrumental)\b", RegexOptions.IgnoreCase), "haslyrics:false"),
    };

    private static readonly Regex _decadeRegex = new(@"\b(?:from the|in the) (\d{2}|\d{4})s\b", RegexOptions.IgnoreCase);

    public static string Process(string naturalQuery)
    {
        if (string.IsNullOrWhiteSpace(naturalQuery)) return string.Empty;

        // 1. MASK QUOTES (Supports escaped \" inside quotes)
        var quotesDict = new Dictionary<string, string>();
        int counter = 0;
        var maskedQuery = Regex.Replace(naturalQuery, @"""(?:\\.|[^""\\])*""", match =>
        {
            string placeholder = $"__QUOTE_{counter++}__";
            quotesDict[placeholder] = match.Value;
            return placeholder;
        });

        // 2. NORMALIZE SLANG
        foreach (var (slang, mathSymbol) in _normalizers)
        {
            maskedQuery = Regex.Replace(maskedQuery, $@"\b{Regex.Escape(slang)}\b", mathSymbol, RegexOptions.IgnoreCase);
        }

        // 3. APPLY DECADE RULE (Handles both "90s" -> 1990-1999 and "1990s" -> 1990-1999)
        maskedQuery = _decadeRegex.Replace(maskedQuery, m =>
        {
            int decade = int.Parse(m.Groups[1].Value);
            if (decade < 100)
                decade += (decade <= DateTime.UtcNow.Year % 100) ? 2000 : 1900;
            int startYear = (decade / 10) * 10;
            return $"year:{startYear}-{startYear + 9}";
        });

        // 4. APPLY EXTRACTION RULES (Single pass — no infinite loops!)
        foreach (var (pattern, replacement) in _rules)
        {
            maskedQuery = pattern.Replace(maskedQuery, replacement);
        }

        // 5. CLEANUP
        maskedQuery = Regex.Replace(maskedQuery, @"\s+", " ");

        // 6. UNMASK QUOTES
        foreach (var kvp in quotesDict)
        {
            maskedQuery = maskedQuery.Replace(kvp.Key, kvp.Value);
        }

        return maskedQuery.Trim();
    }
}

