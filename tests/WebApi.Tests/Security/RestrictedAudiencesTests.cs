using Microsoft.AspNetCore.Http;
using soft.square.net.WebApi.Security;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>The Elsa run viewer's tokens are good on Elsa's own API and nowhere else on the WebApi.</summary>
public sealed class RestrictedAudiencesTests
{
    private const string Own = "modular-webapi";
    private const string Viewer = RestrictedAudiences.ElsaViewerAudience;

    private static bool Allowed(string path, params string[] audiences) =>
        RestrictedAudiences.Allowed(audiences, Own, new PathString(path));

    [Theory]
    [InlineData("/api/elsa/elsa/api/workflow-instances/1")]
    [InlineData("/API/Elsa/elsa/api/workflow-instances/1")]
    [InlineData("/api/elsa/elsa/api")]
    public void A_viewer_token_is_accepted_on_elsas_api(string path) => Allowed(path, Viewer).ShouldBeTrue();

    [Theory]
    // The module's own routes: answering a task and the timeline are never the viewer's.
    [InlineData("/api/elsa/decisions/1")]
    [InlineData("/api/elsa/decisions/1/answer")]
    [InlineData("/api/elsa/runs/1/timeline")]
    [InlineData("/api/elsa/elsa/apix/workflow-instances")]
    [InlineData("/api/elsa/elsa/hubs/workflow-instance")]
    [InlineData("/api/content/posts")]
    [InlineData("/pools/workflow/api/elsa/elsa/api/workflow-instances")]
    [InlineData("/hubs/live")]
    [InlineData("/api/me/permissions")]
    [InlineData("/")]
    public void A_viewer_token_is_no_sign_in_anywhere_else(string path) => Allowed(path, Viewer).ShouldBeFalse();

    [Fact]
    public void The_hosts_own_audience_works_everywhere_as_before()
    {
        Allowed("/api/content/posts", Own).ShouldBeTrue();
        Allowed("/api/elsa/elsa/api/workflow-definitions", Own).ShouldBeTrue();
        Allowed("/api/content/posts", Own, "modular-identity").ShouldBeTrue();
    }

    [Theory]
    [InlineData("/api/content/posts")]
    [InlineData("/api/elsa/elsa/api/workflow-instances")]
    public void A_token_with_both_audiences_or_with_another_beside_the_viewers_is_refused(string path)
    {
        Allowed(path, Own, Viewer).ShouldBeFalse();
        Allowed(path, Viewer, "modular-identity").ShouldBeFalse();
        Allowed(path, "modular-identity").ShouldBeFalse();
        Allowed(path).ShouldBeFalse();
    }
}
