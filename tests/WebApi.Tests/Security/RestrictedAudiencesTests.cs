using Microsoft.AspNetCore.Http;
using soft.square.net.WebApi.Security;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// The Elsa run viewer's tokens are good on Elsa's own API and on Content's run check, and nowhere else on the WebApi.
/// </summary>
public sealed class RestrictedAudiencesTests
{
    private const string Own = "modular-webapi";
    private const string Viewer = RestrictedAudiences.ElsaViewerAudience;

    private const string RunCheck = "/api/content/run-records/post/42/runs/nr0123456789abcdef";

    private static bool Allowed(string path, params string[] audiences) => AllowedBy("GET", path, audiences);

    private static bool AllowedBy(string method, string path, params string[] audiences) =>
        RestrictedAudiences.Allowed(audiences, Own, method, new PathString(path));

    [Theory]
    [InlineData("/api/elsa/elsa/api/workflow-instances/1")]
    [InlineData("/API/Elsa/elsa/api/workflow-instances/1")]
    [InlineData("/api/elsa/elsa/api")]
    public void A_viewer_token_is_accepted_on_elsas_api(string path)
    {
        Allowed(path, Viewer).ShouldBeTrue();
        AllowedBy("POST", path, Viewer).ShouldBeTrue(); // Elsa's own gate says which calls only read
    }

    [Theory]
    [InlineData(RunCheck)]
    [InlineData("/API/Content/Run-Records/post/42/Runs/abc")]
    [InlineData("/api/content/run-records/post/a.b_c:d-e/runs/a.b_c:d-e")]
    public void A_viewer_token_may_ask_contents_run_check(string path) => Allowed(path, Viewer).ShouldBeTrue();

    [Theory]
    [InlineData("HEAD")]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    [InlineData("OPTIONS")]
    [InlineData("TRACE")]
    public void The_run_check_is_for_get_only(string method) => AllowedBy(method, RunCheck, Viewer).ShouldBeFalse();

    [Theory]
    // Less, more, or a trailing or doubled slash.
    [InlineData("/api/content/run-records")]
    [InlineData("/api/content/run-records/post/42")]
    [InlineData("/api/content/run-records/post/42/runs")]
    [InlineData("/api/content/run-records/post/42/runs/")]
    [InlineData(RunCheck + "/")]
    [InlineData(RunCheck + "/more")]
    [InlineData("/api/content/run-records/post/42//runs/abc")]
    [InlineData("/api/content/run-records//42/runs/abc")]
    [InlineData("//api/content/run-records/post/42/runs/abc")]
    // Another module, another word, a pool in front.
    [InlineData("/api/newsroom/run-records/post/42/runs/abc")]
    [InlineData("/api/contentx/run-records/post/42/runs/abc")]
    [InlineData("/api/content/run-recordsx/post/42/runs/abc")]
    [InlineData("/api/content/run-records/post/42/run/abc")]
    [InlineData("/pools/content/api/content/run-records/post/42/runs/abc")]
    [InlineData("/api/content/posts/42/runs/abc/x/y")]
    // Values that could lead elsewhere: dot segments, an encoded slash or percent, a backslash, a bad type.
    [InlineData("/api/content/run-records/post/../runs/abc")]
    [InlineData("/api/content/run-records/post/42/runs/..")]
    [InlineData("/api/content/run-records/post/42%2F..%2F..%2Fposts/runs/abc")]
    [InlineData("/api/content/run-records/post/42/runs/a%2Fb")]
    [InlineData("/api/content/run-records/post/42/runs/a\\b")]
    [InlineData("/api/content/run-records/PO ST/42/runs/abc")]
    public void Nothing_like_the_run_check_is_accepted(string path) => Allowed(path, Viewer).ShouldBeFalse();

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
    [InlineData(RunCheck)]
    public void A_token_with_both_audiences_or_with_another_beside_the_viewers_is_refused(string path)
    {
        Allowed(path, Own, Viewer).ShouldBeFalse();
        Allowed(path, Viewer, "modular-identity").ShouldBeFalse();
        Allowed(path, "modular-identity").ShouldBeFalse();
        Allowed(path, Array.Empty<string>()).ShouldBeFalse();
    }
}
