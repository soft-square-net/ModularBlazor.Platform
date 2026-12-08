using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Lookups;

namespace soft.square.net.WebApi.Modules.Core.Branding;

/// <summary>
/// Platform core's lookups (decision Q21: the platform owns languages, GeoIP owns countries).
/// <list type="bullet">
/// <item><c>branding.languages</c>: the languages the platform speaks, for the UI and for content (translation targets,
/// a post's language, the reader's choice). They are the host's <c>Localization:Cultures</c> (default <c>ar</c>, <c>en</c>),
/// with <c>Localization:DefaultCulture</c> (default Arabic) first. Public, non-personal data: no permission (Q19).</item>
/// </list>
/// The key is the culture name (<c>ar</c>, <c>en</c>, <c>fr-CA</c>). The text is the Arabic name, or the English one when the
/// request runs in English.
/// </summary>
public sealed class LanguageLookups : ILookupModule
{
    public void Register(ILookupBuilder lookups) =>
        lookups.For<LanguageChoice>("languages")
            .Label("Languages", "The languages of the user interface and of content; the default (Arabic) first.")
            .Key(l => l.Code)
            .Text(l => l.NameAr)
            .Text("ar", l => l.NameAr)
            .Text("en", l => l.NameEn)
            .SearchOn(nameof(LanguageChoice.Code), nameof(LanguageChoice.NameAr), nameof(LanguageChoice.NameEn), nameof(LanguageChoice.NativeName))
            .OrderBy(l => l.Order)
            .FilterOn(nameof(LanguageChoice.Direction), "Direction")
            .Columns(nameof(LanguageChoice.NativeName), nameof(LanguageChoice.Direction), nameof(LanguageChoice.IsDefault))
            .Source(Languages.Of);
}

/// <summary>One language of <c>branding.languages</c>.</summary>
/// <param name="Code">The culture name: <c>ar</c>, <c>en</c>, <c>fr-CA</c>.</param>
/// <param name="NativeName">The name in the language itself ("العربية", "English", "Français").</param>
/// <param name="Direction"><c>rtl</c> or <c>ltr</c>.</param>
/// <param name="Order">The position in the list: the default language is 0.</param>
public sealed record LanguageChoice(string Code, string NameAr, string NameEn, string NativeName, string Direction, bool IsDefault, int Order);

/// <summary>The platform's languages, read from the host's request localization (<c>Localization:*</c>).</summary>
public static class Languages
{
    /// <summary>Names of the languages the platform is likely to be set up with; others come from .NET's culture data.</summary>
    private static readonly Dictionary<string, (string Ar, string En, string Native)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ar"] = ("العربية", "Arabic", "العربية"),
        ["en"] = ("الإنجليزية", "English", "English"),
        ["fr"] = ("الفرنسية", "French", "Français"),
        ["es"] = ("الإسبانية", "Spanish", "Español"),
        ["de"] = ("الألمانية", "German", "Deutsch"),
        ["it"] = ("الإيطالية", "Italian", "Italiano"),
        ["pt"] = ("البرتغالية", "Portuguese", "Português"),
        ["tr"] = ("التركية", "Turkish", "Türkçe"),
        ["fa"] = ("الفارسية", "Persian", "فارسی"),
        ["ur"] = ("الأردية", "Urdu", "اردو"),
        ["he"] = ("العبرية", "Hebrew", "עברית"),
        ["ru"] = ("الروسية", "Russian", "Русский"),
        ["zh"] = ("الصينية", "Chinese", "中文"),
        ["ja"] = ("اليابانية", "Japanese", "日本語"),
        ["hi"] = ("الهندية", "Hindi", "हिन्दी"),
        ["id"] = ("الإندونيسية", "Indonesian", "Bahasa Indonesia"),
        ["ms"] = ("الملايوية", "Malay", "Bahasa Melayu"),
        ["bn"] = ("البنغالية", "Bengali", "বাংলা"),
        ["sw"] = ("السواحيلية", "Swahili", "Kiswahili"),
        ["ku"] = ("الكردية", "Kurdish", "Kurdî"),
    };

    private static readonly HashSet<string> RightToLeft = new(StringComparer.OrdinalIgnoreCase) { "ar", "he", "fa", "ur", "ps", "sd", "ug", "yi", "dv", "ckb" };

    /// <summary>The lookup's source: the request localization the host configured (the module container falls back to the host's).</summary>
    public static IQueryable<LanguageChoice> Of(IServiceProvider services)
    {
        var options = services.GetService<IOptions<RequestLocalizationOptions>>()?.Value;
        var defaultCulture = options?.DefaultRequestCulture.UICulture.Name;
        var cultures = options?.SupportedUICultures?.Select(c => c.Name).ToArray();
        return List(string.IsNullOrEmpty(defaultCulture) ? "ar" : defaultCulture, cultures is { Length: > 0 } ? cultures : ["ar", "en"]).AsQueryable();
    }

    /// <summary>The default language first, then the others in their configured order; each culture once.</summary>
    public static IReadOnlyList<LanguageChoice> List(string defaultCulture, IEnumerable<string> cultures)
    {
        var codes = new List<string> { defaultCulture };
        codes.AddRange(cultures.Where(c => !string.IsNullOrWhiteSpace(c)));
        return [.. codes
            .Select(c => c.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select((code, i) => Describe(code, string.Equals(code, defaultCulture, StringComparison.OrdinalIgnoreCase), i))];
    }

    private static LanguageChoice Describe(string code, bool isDefault, int order)
    {
        var language = code.Split('-')[0];
        var direction = RightToLeft.Contains(language) ? "rtl" : "ltr";
        if (Known.TryGetValue(code, out var exact)) return new(code, exact.Ar, exact.En, exact.Native, direction, isDefault, order);

        // A regional culture (ar-EG, en-GB): the language's names, with .NET's region when it knows the culture.
        CultureInfo? culture = null;
        try { culture = CultureInfo.GetCultureInfo(code); } catch (CultureNotFoundException) { }
        if (Known.TryGetValue(language, out var known))
        {
            var region = culture is { IsNeutralCulture: false } && code.Contains('-') ? $" ({code[(language.Length + 1)..]})" : "";
            return new(code, known.Ar + region, known.En + region, culture?.NativeName ?? known.Native, direction, isDefault, order);
        }

        var english = culture?.EnglishName is { Length: > 0 } e && !e.StartsWith("Unknown", StringComparison.Ordinal) ? e : code;
        return new(code, english, english, culture?.NativeName is { Length: > 0 } n ? n : english, direction, isDefault, order);
    }
}
