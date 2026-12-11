using System.Linq.Expressions;
using System.Text;

namespace soft.square.net.WebApi.Lookups;

/// <summary>
/// The lookup engine's Arabic folding (<c>FoldArabic()</c>): the same rules as the client's
/// <c>soft.square.net.ModularBlazor.Abstractions.Localization.ArabicFold</c> (a test keeps the two equal). The query is
/// folded in C#; the column in SQL, as nested <c>REPLACE</c> calls that EF translates on every supported provider.
/// <para>Unload safety: plain arrays of chars and one <see cref="string.Replace(string, string)"/> MethodInfo from the
/// BCL; nothing keyed by a module's types.</para>
/// </summary>
internal static class ArabicFolding
{
    /// <summary>أ / إ / آ → ا, ة → ه, ى → ي, ؤ → و, ئ → ي.</summary>
    internal static readonly (char From, char To)[] Replacements =
    [
        ('أ', 'ا'),
        ('إ', 'ا'),
        ('آ', 'ا'),
        ('ة', 'ه'),
        ('ى', 'ي'),
        ('ؤ', 'و'),
        ('ئ', 'ي')
    ];

    /// <summary>Tatweel, tashkeel U+064B–U+0652 and the superscript alef U+0670: dropped.</summary>
    internal static readonly char[] Removed =
        ['ـ', 'ً', 'ٌ', 'ٍ', 'َ', 'ُ', 'ِ', 'ّ', 'ْ', 'ٰ'];

    private static readonly System.Reflection.MethodInfo Replace = typeof(string).GetMethod(nameof(string.Replace), [typeof(string), typeof(string)])!;

    /// <summary>Folds a query in C#.</summary>
    internal static string Fold(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (Array.IndexOf(Removed, c) >= 0) continue;
            var to = c;
            foreach (var (from, replacement) in Replacements)
                if (c == from) { to = replacement; break; }
            builder.Append(to);
        }
        return builder.ToString();
    }

    /// <summary>
    /// <c>member.Replace("أ", "ا")...Replace("ـ", "")</c>: one <c>REPLACE</c> per rule, with constant (not user) text, so
    /// the SQL is the same for every request and its plan is reused.
    /// </summary>
    internal static Expression Column(Expression member)
    {
        var folded = member;
        foreach (var (from, to) in Replacements)
            folded = Expression.Call(folded, Replace, Expression.Constant(from.ToString()), Expression.Constant(to.ToString()));
        foreach (var removed in Removed)
            folded = Expression.Call(folded, Replace, Expression.Constant(removed.ToString()), Expression.Constant(""));
        return folded;
    }
}
