using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace soft.square.net.ClientModules.Tests;

/// <summary>
/// The Content Designer's published pages link two MudTail stylesheets by plain URL. The Blazor client host serves them
/// (the same files UI.MudTail embeds), and the editorial pack keeps their media inside the page. These guard the
/// committed build and the host's settings; the responses themselves are checked in a browser.
/// </summary>
public sealed class PublicSiteStylesheetTests
{
    private const string Address = "_content/soft.square.net.UI.MudTail/css/";

    private static string Repository([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));

    private static string Read(string path) => File.ReadAllText(Path.Combine(Repository(), path));

    /// <summary>The module's stylesheets are a committed build: a source change that was not rebuilt ships nowhere.</summary>
    [Fact]
    public void The_built_editorial_pack_keeps_media_inside_the_page_without_beating_any_rule_that_sizes_it()
    {
        var css = Read("modules/client/UI.MudTail/wwwroot/css/packs/editorial.min.css");

        // :where() around the whole selector: no specificity, so tokens (aspect boxes, width) and site CSS win.
        css.ShouldContain(":where([data-mb-page] :is(img,video,audio,iframe)){max-inline-size:100%}");
        css.ShouldContain(":where([data-mb-page] :is(img,video)){block-size:auto}");
    }

    [Fact]
    public void The_client_host_serves_exactly_the_two_stylesheets_published_pages_link()
    {
        var client = Path.Combine(Repository(), "src/apps/blazor/ModularBlazor.BlzWebClient");
        var served = XDocument.Load(Path.Combine(client, "ModularBlazor.BlzWebClient.csproj"))
            .Descendants("_PublicSiteCss")
            .Select(item => (
                File: item.Attribute("Include")!.Value.Replace("$(_PublicSiteCssRoot)", ""),
                Address: item.Attribute("TargetPath")!.Value))
            .ToList();

        served.Select(s => s.Address).ShouldBe([Address + "mudtail.min.css", Address + "packs/editorial.min.css"]);
        foreach (var (file, address) in served)
        {
            // The address is the file's own place in the module, and the module has it.
            address.ShouldBe(Address + file);
            File.Exists(Path.Combine(Repository(), "modules/client/UI.MudTail/wwwroot/css", file)).ShouldBeTrue(file);
        }
    }

    [Fact]
    public void The_published_client_answers_404_for_a_missing_static_asset_and_never_the_app()
    {
        var nginx = Read("src/apps/blazor/ModularBlazor.BlzWebClient/deploy/nginx.conf").ReplaceLineEndings("\n");

        var start = nginx.IndexOf("location ^~ /_content/ {", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0);
        var location = nginx[start..nginx.IndexOf('}', start)];
        location.ShouldContain("try_files $uri =404;");
        nginx.ShouldNotContain("autoindex on");
    }
}
