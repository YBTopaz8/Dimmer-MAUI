using System.Buffers;
using System.Globalization;

namespace Dimmer.DimmerSearch.TQL;

/// <summary>
/// Case- and accent-insensitive text matching for TQL ("doree" matches "Dorée" and vice versa).
/// Comparison happens at query time only; stored values are never modified.
/// </summary>
public static class TqlTextMatcher
{
    private const CompareOptions Options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    // Above this length (in practice: SearchableText, which includes lyrics) collation gets too slow
    // to run over a whole library, so Contains switches to a cheaper per-character comparison.
    private const int MaxCollationLength = 512;

    private static readonly CompareInfo Comparer = CultureInfo.InvariantCulture.CompareInfo;

    // Lazily filled: accented character -> base character ('\0' = not computed yet).
    private static readonly char[] BaseChars = new char[char.MaxValue + 1];

    public static bool AreEqual(string source, string query) =>
        source.Equals(query, StringComparison.OrdinalIgnoreCase)
        || (NeedsCollation(source, query) && Comparer.Compare(source, query, Options) == 0);

    public static bool Contains(string source, string query) =>
        source.Contains(query, StringComparison.OrdinalIgnoreCase)
        || (NeedsCollation(source, query)
            && (source.Length <= MaxCollationLength
                ? Comparer.IndexOf(source, query, Options) >= 0
                : ContainsIgnoringMarks(source, query)));

    public static bool StartsWith(string source, string query) =>
        source.StartsWith(query, StringComparison.OrdinalIgnoreCase)
        || (NeedsCollation(source, query) && Comparer.IsPrefix(source, query, Options));

    public static bool EndsWith(string source, string query) =>
        source.EndsWith(query, StringComparison.OrdinalIgnoreCase)
        || (NeedsCollation(source, query) && Comparer.IsSuffix(source, query, Options));

    // Two ASCII strings have no accents to ignore, so the cheap ordinal result is already final.
    private static bool NeedsCollation(string source, string query) =>
        !Ascii.IsValid(source) || !Ascii.IsValid(query);

    private static bool ContainsIgnoringMarks(string source, string query)
    {
        char[] sourceBuffer = ArrayPool<char>.Shared.Rent(source.Length);
        char[] queryBuffer = ArrayPool<char>.Shared.Rent(query.Length);
        try
        {
            ReadOnlySpan<char> strippedSource = sourceBuffer.AsSpan(0, StripMarks(source, sourceBuffer));
            ReadOnlySpan<char> strippedQuery = queryBuffer.AsSpan(0, StripMarks(query, queryBuffer));
            return strippedSource.Contains(strippedQuery, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(sourceBuffer);
            ArrayPool<char>.Shared.Return(queryBuffer);
        }
    }

    private static int StripMarks(string text, char[] destination)
    {
        int length = 0;
        foreach (char c in text)
        {
            if (char.IsAscii(c))
                destination[length++] = c;
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                destination[length++] = GetBaseChar(c);
        }
        return length;
    }

    private static char GetBaseChar(char c)
    {
        char cached = BaseChars[c];
        if (cached != '\0')
            return cached;

        char result = c;
        if (char.IsLetter(c))
        {
            // Only strip real accents: Hangul syllables also decompose, but into letters.
            string decomposed = c.ToString().Normalize(NormalizationForm.FormD);
            if (decomposed.Skip(1).All(m => CharUnicodeInfo.GetUnicodeCategory(m) == UnicodeCategory.NonSpacingMark))
                result = decomposed[0];
        }
        return BaseChars[c] = result;
    }
}
