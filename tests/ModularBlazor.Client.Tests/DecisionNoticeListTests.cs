using System.Net;
using System.Text;
using soft.square.net.ModularBlazor.BlzWebClient.Services.Decisions;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>"A decision is waiting for you" closes once the question no longer waits for the person.</summary>
public sealed class DecisionNoticeListTests : IDisposable
{
    private readonly Module _module = new();
    private readonly HttpClient _http;
    private readonly DecisionNoticeList _notices;

    public DecisionNoticeListTests()
    {
        _http = new HttpClient(_module) { BaseAddress = new Uri("https://server.test/") };
        _notices = new DecisionNoticeList(() => _http);
    }

    public void Dispose() => _http.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DecisionNotice Notice(string id) => new(new DecisionRef("leave", id), $"leave:decision:{id}", id, null);

    [Theory]
    [InlineData(HttpStatusCode.OK, "answered", false)]
    [InlineData(HttpStatusCode.OK, "cancelled", false)]
    [InlineData(HttpStatusCode.OK, "open", false)] // open, and no longer theirs to answer
    [InlineData(HttpStatusCode.NotFound, null, false)]
    [InlineData(HttpStatusCode.Forbidden, null, false)]
    public async Task A_question_that_is_over_loses_its_notice(HttpStatusCode status, string? state, bool canAnswer)
    {
        _notices.Add(Notice("1"));
        _module.Answers["api/leave/decisions/1"] = (status, state, canAnswer);

        (await _notices.RecheckAsync("leave:decision:1", Ct)).ShouldBeTrue();

        _notices.Shown.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "open", true)]
    [InlineData(HttpStatusCode.Unauthorized, null, false)]
    [InlineData(HttpStatusCode.InternalServerError, null, false)]
    public async Task A_notice_stays_while_the_question_waits_or_cannot_be_read(HttpStatusCode status, string? state, bool canAnswer)
    {
        _notices.Add(Notice("1"));
        _module.Answers["api/leave/decisions/1"] = (status, state, canAnswer);

        (await _notices.RecheckAsync("leave:decision:1", Ct)).ShouldBeFalse();

        _notices.Shown.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_notice_stays_without_a_connection()
    {
        _notices.Add(Notice("1"));
        _module.Offline = true;

        (await _notices.RecheckAsync(null, Ct)).ShouldBeFalse();

        _notices.Shown.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_change_of_one_item_asks_only_about_its_notice()
    {
        _notices.Add(Notice("1"));
        _notices.Add(Notice("2"));
        _module.Answers["api/leave/decisions/2"] = (HttpStatusCode.OK, "answered", false);

        await _notices.RecheckAsync("leave:request:9", Ct); // some other item of the person's
        _module.Read.ShouldBeEmpty();
        await _notices.RecheckAsync("leave:decision:2", Ct);

        _module.Read.ShouldBe(["api/leave/decisions/2"]);
        _notices.Shown.Select(n => n.Title).ShouldBe(["1"]);
    }

    [Fact]
    public async Task A_change_that_names_no_item_asks_about_every_notice()
    {
        _notices.Add(Notice("1"));
        _notices.Add(Notice("2"));
        _module.Answers["api/leave/decisions/1"] = (HttpStatusCode.OK, "open", true);
        _module.Answers["api/leave/decisions/2"] = (HttpStatusCode.OK, "open", false);

        await _notices.RecheckAsync(null, Ct);

        _module.Read.Count.ShouldBe(2);
        _notices.Shown.Select(n => n.Title).ShouldBe(["1"]);
    }

    [Fact]
    public async Task A_newer_notice_that_arrives_while_the_old_one_is_read_stays()
    {
        _notices.Add(Notice("1"));
        _module.Answers["api/leave/decisions/1"] = (HttpStatusCode.OK, "cancelled", false);
        var newer = Notice("1");
        _module.BeforeAnswering = () => _notices.Add(newer);

        (await _notices.RecheckAsync("leave:decision:1", Ct)).ShouldBeFalse();

        _notices.Shown.ShouldHaveSingleItem().ShouldBeSameAs(newer);
    }

    [Fact]
    public void At_most_three_are_shown_the_newest_last()
    {
        foreach (var id in new[] { "1", "2", "3", "4", "2" }) _notices.Add(Notice(id));

        _notices.Shown.Select(n => n.Title).ShouldBe(["3", "4", "2"]);
    }

    private sealed class Module : HttpMessageHandler
    {
        public Dictionary<string, (HttpStatusCode Status, string? State, bool CanAnswer)> Answers { get; } = [];
        public List<string> Read { get; } = [];
        public bool Offline { get; set; }
        public Action? BeforeAnswering { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Offline) throw new HttpRequestException("offline");
            var path = request.RequestUri!.AbsolutePath.TrimStart('/');
            Read.Add(path);
            BeforeAnswering?.Invoke();
            var (status, state, canAnswer) = Answers[path];
            var response = new HttpResponseMessage(status);
            if (state is not null)
                response.Content = new StringContent(
                    $$"""{"id":"1","state":"{{state}}","canAnswer":{{(canAnswer ? "true" : "false")}}}""", Encoding.UTF8, "application/json");
            return Task.FromResult(response);
        }
    }
}
