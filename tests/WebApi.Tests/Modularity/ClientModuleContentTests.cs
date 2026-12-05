using Microsoft.AspNetCore.Http;
using soft.square.net.WebApi.Modularity;

namespace soft.square.net.WebApi.Tests.Modularity;

/// <summary>/_content/{packageId}/** goes to the client-modules core module, for GET and HEAD only.</summary>
public sealed class ClientModuleContentTests
{
    [Theory]
    [InlineData("GET", "/_content/soft.square.net.UI.MudTail/css/mudtail.min.css", "/api/client-modules/content/soft.square.net.UI.MudTail/css/mudtail.min.css")]
    [InlineData("HEAD", "/_content/soft.square.net.UI.MudTail/css/packs/editorial.min.css", "/api/client-modules/content/soft.square.net.UI.MudTail/css/packs/editorial.min.css")]
    [InlineData("GET", "/_CONTENT/UI.MudTail/js/module.js", "/api/client-modules/content/UI.MudTail/js/module.js")]
    public void Static_web_asset_addresses_go_to_the_client_modules_module(string method, string path, string expected) =>
        ClientModuleContent.Rewrite(method, new PathString(path), "/api").ShouldBe(new PathString(expected));

    [Theory]
    [InlineData("POST", "/_content/soft.square.net.UI.MudTail/css/mudtail.min.css")]
    [InlineData("GET", "/api/client-modules/manifest")]
    [InlineData("GET", "/_contentx/a.css")]
    [InlineData("GET", "/x/_content/a.css")]
    public void Other_requests_are_left_alone(string method, string path) =>
        ClientModuleContent.Rewrite(method, new PathString(path), "/api").ShouldBeNull();

    [Fact]
    public void The_module_route_base_is_followed() =>
        ClientModuleContent.Rewrite("GET", new PathString("/_content/A/b.css"), "/platform/")
            .ShouldBe(new PathString("/platform/client-modules/content/A/b.css"));
}
