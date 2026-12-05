using System.Text.Json;
using soft.square.net.ModularBlazor.BlzWebClient.Services;
using soft.square.net.ModularBlazor.BlzWebClient.Services.Decisions;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>How the "My work" page shows what GET /api/my-work answers.</summary>
public sealed class MyWorkViewTests
{
    [Theory]
    [InlineData("InProgress", "In progress")]
    [InlineData("in-progress", "In progress")]
    [InlineData("in_review", "In review")]
    [InlineData("ReadyForDesk", "Ready for desk")]
    [InlineData("NeedsModeration", "Needs moderation")]
    [InlineData("post-project", "Post project")]
    [InlineData("accepted", "Accepted")]
    [InlineData("AMPReady", "AMP ready")]
    [InlineData("-", "-")]
    public void A_modules_name_is_made_readable(string name, string expected) => MyWorkView.Readable(name).ShouldBe(expected);

    [Fact]
    public void The_owners_title_wins_then_the_apps_translation_of_the_readable_name()
    {
        var titles = new Dictionary<string, string> { ["ar"] = "قيد الإنتاج" };
        string Translate(string text) => text == "In production" ? "مترجم" : text;

        MyWorkView.Label(titles, "InProduction", "ar", Translate).ShouldBe("قيد الإنتاج");
        MyWorkView.Label(titles, "InProduction", "en", t => t).ShouldBe("In production");
        MyWorkView.Label(null, "InProduction", "ar", Translate).ShouldBe("مترجم");
        MyWorkView.Label(null, "Untranslated", "ar", Translate).ShouldBe("Untranslated");
    }

    [Fact]
    public void The_decision_notice_picks_its_title_the_way_the_list_does()
    {
        // The live message as it arrives, with and without titles (an older host sends none).
        var message = JsonSerializer.Deserialize<DecisionRequestedDto>(
            """{"item":"elsa:decision:1","title":"Approve leave","titles":{"en":"Approve leave","ar":"اعتماد إجازة"},"page":null}""",
            JsonSerializerOptions.Web)!;
        var old = JsonSerializer.Deserialize<DecisionRequestedDto>("""{"item":"elsa:decision:1","title":"Approve leave"}""",
            JsonSerializerOptions.Web)!;

        MyWorkView.ItemTitle(message.Titles, message.Title!, "ar").ShouldBe("اعتماد إجازة");
        MyWorkView.ItemTitle(message.Titles, message.Title!, "fr").ShouldBe("Approve leave");
        MyWorkView.ItemTitle(old.Titles, old.Title!, "ar").ShouldBe("Approve leave");
    }

    [Fact]
    public void An_items_title_is_its_modules_title_in_the_readers_language_else_its_one_title()
    {
        var item = new MyWorkItemDto(new MyWorkRefDto("impersonation", "notice", "1"), "Acme Admin acted as you", "Unread", false,
            new MyWorkAssigneeDto("user", "u1"), null, null, null, DateTimeOffset.UnixEpoch,
            Titles: new Dictionary<string, string> { ["ar"] = "عمل Acme Admin باسمك", ["en"] = "Acme Admin acted as you" });

        MyWorkView.ItemTitle(item, "ar").ShouldBe("عمل Acme Admin باسمك");
        MyWorkView.ItemTitle(item, "ar-EG").ShouldBe("عمل Acme Admin باسمك"); // the language without its region
        MyWorkView.ItemTitle(item, "fr").ShouldBe("Acme Admin acted as you");
        MyWorkView.ItemTitle(item with { Titles = null }, "ar").ShouldBe("Acme Admin acted as you");
    }

    [Fact]
    public void Items_are_grouped_by_the_shown_state_in_list_order_with_closed_groups_last()
    {
        var items = new[]
        {
            Item("1", "Published", closed: true), Item("2", "InProgress"), Item("3", "submitted"), Item("4", "in-progress")
        };

        MyWorkView.Group([items[1] with { AlsoCanDecide = true }, items[1] with { AlsoCanDecide = false }],
                i => MyWorkView.Readable(i.State), "Mine too")
            .Select(g => (g.Label == "Mine too", g.Also, g.Items.Count)).ShouldBe([(false, false, 1), (true, true, 1)]);

        var groups = MyWorkView.Group(items, i => MyWorkView.Readable(i.State));

        groups.Select(g => g.Label).ShouldBe(["In progress", "Submitted", "Published"]);
        groups[0].Items.Select(i => i.Item.Id).ShouldBe(["2", "4"]);
        groups[2].Closed.ShouldBeTrue();
    }

    [Theory]
    [InlineData("newsroom/projects/7")]
    [InlineData("orders/a%2F1?tab=x")]
    public void A_page_of_the_app_is_linked(string page) => MyWorkView.SafePage(page).ShouldBe(page);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/contents/1")]
    [InlineData("//evil.example/1")]
    [InlineData("https://evil.example/1")]
    [InlineData("javascript:alert(1)")]
    [InlineData("contents\\1")]
    [InlineData("contents/../admin")]
    [InlineData("contents/ 1")]
    [InlineData("?x=1")]
    public void Anything_else_is_not_linked(string? page) => MyWorkView.SafePage(page).ShouldBeNull();

    [Theory]
    [InlineData(0, 0)]
    [InlineData(50, 0)]
    [InlineData(51, 50)]
    [InlineData(120, 100)]
    public void The_last_page_starts_where_its_first_item_is(int total, int skip) => MyWorkView.LastPageSkip(total, 50).ShouldBe(skip);

    private static MyWorkItemDto Item(string id, string state, bool closed = false) =>
        new(new MyWorkRefDto("m", "t", id), id, state, closed, new MyWorkAssigneeDto("user", "u"), null, null, null, DateTimeOffset.UnixEpoch);
}
