using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Localization;
using soft.square.net.WebApi.Lookups;
using soft.square.net.WebApi.Modules.Core.Branding;

namespace soft.square.net.WebApi.Tests.Lookups;

/// <summary>Platform core's <c>branding.languages</c>: the host's cultures, Arabic first, names in Arabic and English, no permission.</summary>
public sealed class LanguageLookupsTests
{
    private static ServiceProvider Services(params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value))
            .Build();
        return new ServiceCollection().AddPlatformLocalization(configuration).BuildServiceProvider();
    }

    /// <summary>Discovers the lookups the way the host does, from the module's whole assembly and its manifest.</summary>
    private static LookupSet Discover()
    {
        var declared = new BrandingModule().Manifest.Permissions.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        return LookupSet.Discover(typeof(BrandingModule).Assembly, "branding", "branding", declared)!;
    }

    private static async Task<T> InCulture<T>(string culture, Func<Task<T>> run)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try { return await run(); }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    [Fact]
    public void The_branding_module_declares_a_public_languages_lookup()
    {
        var set = Discover();
        var languages = set.Get("languages");

        languages.RequiredPermission.ShouldBeNull();
        var descriptor = languages.Describe("branding", "branding");
        descriptor.Key.ShouldBe("branding.languages");
        descriptor.Permission.ShouldBeNull();
        descriptor.ParentKind.ShouldBeNull();
        descriptor.SearchFields.ShouldBe(["Code", "NameAr", "NameEn", "NativeName"]);
        descriptor.Columns.ShouldBe(["NativeName", "Direction", "IsDefault"]);
    }

    [Fact]
    public async Task By_default_it_lists_arabic_first_then_english_with_arabic_names()
    {
        using var services = Services();
        var page = await InCulture("ar", () => Discover().Get("languages").SearchAsync(services, new LookupQuery(), CancellationToken.None));

        page.Items.Select(i => i.Key).ShouldBe(["ar", "en"]);
        page.Items.Select(i => i.Text).ShouldBe(["العربية", "الإنجليزية"]);
        page.Items[0].Extra!["IsDefault"].ShouldBe("true");
        page.Items[0].Extra!["Direction"].ShouldBe("rtl");
        page.Items[1].Extra!["NativeName"].ShouldBe("English");
        page.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task An_english_request_gets_english_names()
    {
        using var services = Services();
        var page = await InCulture("en", () => Discover().Get("languages").SearchAsync(services, new LookupQuery(), CancellationToken.None));

        page.Items.Select(i => i.Text).ShouldBe(["Arabic", "English"]);
    }

    [Fact]
    public async Task It_follows_the_hosts_cultures_and_keeps_the_default_first()
    {
        using var services = Services(
            ("Localization:DefaultCulture", "ar"),
            ("Localization:Cultures:0", "en"),
            ("Localization:Cultures:1", "fr"),
            ("Localization:Cultures:2", "ar"));
        var page = await InCulture("en", () => Discover().Get("languages").SearchAsync(services, new LookupQuery(), CancellationToken.None));

        page.Items.Select(i => i.Key).ShouldBe(["ar", "en", "fr"]);
        page.Items.Select(i => i.Text).ShouldBe(["Arabic", "English", "French"]);
    }

    [Fact]
    public async Task Search_and_resolve_work_in_both_languages()
    {
        using var services = Services();
        var lookup = Discover().Get("languages");

        (await InCulture("ar", () => lookup.SearchAsync(services, new LookupQuery { Q = "english" }, CancellationToken.None)))
            .Items.Select(i => i.Key).ShouldBe(["en"]);
        (await InCulture("en", () => lookup.SearchAsync(services, new LookupQuery { Q = "العربية" }, CancellationToken.None)))
            .Items.Select(i => i.Key).ShouldBe(["ar"]);
        (await InCulture("ar", () => lookup.ResolveAsync(services, ["en", "xx"], null, CancellationToken.None)))
            .Select(i => (i.Key, i.Text)).ShouldBe([("en", "الإنجليزية")]);
        (await lookup.SearchAsync(services, new LookupQuery { Filters = [new LookupFilter("Direction", "eq", "rtl")] }, CancellationToken.None))
            .Items.Select(i => i.Key).ShouldBe(["ar"]);
    }

    [Fact]
    public void Regional_and_unknown_cultures_still_get_names()
    {
        var list = Languages.List("ar", ["ar-EG", "en-GB", "nl"]);

        list.Select(l => l.Code).ShouldBe(["ar", "ar-EG", "en-GB", "nl"]);
        list.Single(l => l.Code == "ar-EG").ShouldSatisfyAllConditions(
            l => l.NameAr.ShouldBe("العربية (EG)"),
            l => l.NameEn.ShouldBe("Arabic (EG)"),
            l => l.Direction.ShouldBe("rtl"),
            l => l.IsDefault.ShouldBeFalse());
        list.Single(l => l.Code == "nl").NameEn.ShouldBe("Dutch");
        list.Single(l => l.Code == "ar").ShouldSatisfyAllConditions(l => l.IsDefault.ShouldBeTrue(), l => l.Order.ShouldBe(0));
    }
}
