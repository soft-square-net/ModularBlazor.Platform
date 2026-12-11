using System.Text;

namespace soft.square.net.ModularBlazor.Abstractions.Localization;

/// <summary>
/// Folds Arabic text so that spellings readers treat as the same word compare equal: أ / إ / آ → ا, ة → ه, ى → ي,
/// ؤ → و, ئ → ي, and tatweel (ـ) and the tashkeel marks (U+064B–U+0652, U+0670) are dropped. So «صوره» finds «صورة»,
/// «اسلام» finds «إسلام», and «مُحَمَّد» finds «محمد».
/// <para>The lookup engine applies the same rules on the server (a lookup registered with <c>FoldArabic()</c>), so a
/// client can use <see cref="Matches"/> to highlight what a lookup search matched. Other text (Latin letters, digits)
/// passes through unchanged; <see cref="Matches"/> also ignores case.</para>
/// </summary>
public static class ArabicFold
{
    /// <summary>The letters replaced, in order: each <c>From</c> becomes <c>To</c>.</summary>
    public static IReadOnlyList<(char From, char To)> Replacements { get; } =
    [
        ('أ', 'ا'), // أ → ا
        ('إ', 'ا'), // إ → ا
        ('آ', 'ا'), // آ → ا
        ('ة', 'ه'), // ة → ه
        ('ى', 'ي'), // ى → ي
        ('ؤ', 'و'), // ؤ → و
        ('ئ', 'ي')  // ئ → ي
    ];

    /// <summary>The characters dropped: tatweel, the tashkeel marks U+064B–U+0652 and the superscript alef U+0670.</summary>
    public static IReadOnlyList<char> Removed { get; } =
        ['ـ', 'ً', 'ٌ', 'ٍ', 'َ', 'ُ', 'ِ', 'ّ', 'ْ', 'ٰ'];

    /// <summary>True when <paramref name="c"/> is dropped by the fold.</summary>
    public static bool IsRemoved(char c) => c == 'ـ' || c is >= 'ً' and <= 'ْ' || c == 'ٰ';

    /// <summary>The folded form of one character, or null when it is dropped.</summary>
    public static char? FoldChar(char c) => c switch
    {
        'أ' or 'إ' or 'آ' => 'ا',
        'ة' => 'ه',
        'ى' or 'ئ' => 'ي',
        'ؤ' => 'و',
        _ when IsRemoved(c) => null,
        _ => c
    };

    /// <summary>Folds <paramref name="text"/> (case is kept). Null stays null.</summary>
    public static string? Fold(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
            if (FoldChar(c) is { } folded) builder.Append(folded);
        return builder.ToString();
    }

    /// <summary>True when the folded <paramref name="text"/> contains the folded <paramref name="query"/>, ignoring case.</summary>
    public static bool Contains(string? text, string? query) => Matches(text, query).Count > 0;

    /// <summary>
    /// Where the folded <paramref name="query"/> occurs in <paramref name="text"/>, ignoring case, as ranges of the original
    /// text (not the folded one), in order and not overlapping. A range ends after any marks on its last letter, so a
    /// highlight never splits a letter from its tashkeel. An empty query (or one that folds to nothing) matches nothing.
    /// </summary>
    public static IReadOnlyList<ArabicFoldMatch> Matches(string? text, string? query)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query)) return [];
        var needle = Folded(query, origins: null);
        if (needle.Length == 0) return [];

        var origins = new List<int>(text.Length);
        var haystack = Folded(text, origins);
        var matches = new List<ArabicFoldMatch>();
        var from = 0;
        while (from <= haystack.Length - needle.Length)
        {
            var at = haystack.IndexOf(needle, from, StringComparison.Ordinal);
            if (at < 0) break;
            var start = origins[at];
            var end = origins[at + needle.Length - 1] + 1;
            while (end < text.Length && IsRemoved(text[end])) end++;
            matches.Add(new ArabicFoldMatch(start, end - start));
            from = at + needle.Length;
        }
        return matches;
    }

    /// <summary>Folds and lowercases; <paramref name="origins"/> gets each folded character's index in the original.</summary>
    private static string Folded(string text, List<int>? origins)
    {
        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (FoldChar(text[i]) is not { } folded) continue;
            builder.Append(char.ToLowerInvariant(folded));
            origins?.Add(i);
        }
        return builder.ToString();
    }
}

/// <summary>A range of the original text that a folded search matched (<see cref="ArabicFold.Matches"/>).</summary>
/// <param name="Start">The index of the first matched character.</param>
/// <param name="Length">How many characters of the original text the match covers, marks included.</param>
public readonly record struct ArabicFoldMatch(int Start, int Length)
{
    /// <summary>The index after the last matched character.</summary>
    public int End => Start + Length;
}
