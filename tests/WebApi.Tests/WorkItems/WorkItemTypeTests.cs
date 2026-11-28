using System.Text.Json;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modularity;

namespace soft.square.net.WebApi.Tests.WorkItems;

/// <summary>What a module declares per work-item type (page and closed states), and the removal event.</summary>
public sealed class WorkItemTypeTests
{
    [Theory]
    [InlineData("newsroom/projects/{id}")]
    [InlineData("contents/items/{id}/edit")]
    [InlineData("contents?item={id}")]
    [InlineData("contents#{id}")]
    public void A_page_of_the_app_with_the_id_in_it_is_accepted(string pattern) =>
        WorkItemTypeDefinition.IsValidPagePattern(pattern).ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("/contents/{id}")]
    [InlineData("//evil.example/{id}")]
    [InlineData("https://evil.example/{id}")]
    [InlineData("javascript:alert({id})")]
    [InlineData("contents\\{id}")]
    [InlineData("contents/ {id}")]
    [InlineData("contents/items")]
    [InlineData("contents/{id}/{other}")]
    [InlineData("{id}")]
    [InlineData("{id}/edit")]
    [InlineData("contents/../{id}")]
    public void Anything_that_could_leave_the_app_or_lacks_the_id_is_refused(string pattern) =>
        WorkItemTypeDefinition.IsValidPagePattern(pattern).ShouldBeFalse();

    [Fact]
    public void The_id_is_escaped_into_the_page()
    {
        new WorkItemTypeDefinition("order") { PagePattern = "orders/{id}" }.PageOf("a/b?c d").ShouldBe("orders/a%2Fb%3Fc%20d");
        new WorkItemTypeDefinition("order").PageOf("1").ShouldBeNull();
    }

    [Fact]
    public void A_manifest_may_declare_types_with_and_without_a_page() =>
        ModuleRuntime.ValidateWorkItemTypes(
        [
            new("post-project") { PagePattern = "newsroom/projects/{id}", ClosedStates = ["Done"] },
            new("content"),
        ]);

    [Fact]
    public void Bad_declarations_are_refused()
    {
        Should.Throw<ModuleException>(() => ModuleRuntime.ValidateWorkItemTypes([new("Post")]));
        Should.Throw<ModuleException>(() => ModuleRuntime.ValidateWorkItemTypes([new("a:b")]));
        Should.Throw<ModuleException>(() => ModuleRuntime.ValidateWorkItemTypes([new("post") { PagePattern = "/posts/{id}" }]));
        Should.Throw<ModuleException>(() => ModuleRuntime.ValidateWorkItemTypes([new("post") { ClosedStates = [" "] }]));
        Should.Throw<ModuleException>(() => ModuleRuntime.ValidateWorkItemTypes([new("post"), new("post")]));
    }

    [Fact]
    public void A_removal_is_published_per_module_and_matched_by_the_any_pattern()
    {
        WorkItemEvents.Removed("content").ShouldBe("content.work-item-removed.v1");
        IntegrationTypes.IsValidPattern(WorkItemEvents.AnyRemoved).ShouldBeTrue();
        IntegrationTypes.Matches(WorkItemEvents.AnyRemoved, "content.designer.work-item-removed.v1").ShouldBeTrue();
        IntegrationTypes.Matches(WorkItemEvents.AnyRemoved, "content.work-item-assigned.v1").ShouldBeFalse();
        WorkItemEvents.IsRemoved("newsroom.work-item-removed.v1").ShouldBeTrue();
        WorkItemEvents.ModuleOf("newsroom.work-item-removed.v1").ShouldBe("newsroom");
    }

    [Fact]
    public void A_snapshot_from_an_older_module_has_no_sequence()
    {
        const string json = """
            {"ref":{"module":"content","type":"content","id":"1"},"title":"T","state":"assigned",
             "assignee":{"kind":"user","id":"u1"},"dueAt":null,"unitId":null}
            """;

        var snapshot = JsonSerializer.Deserialize<WorkItemSnapshot>(json, IntegrationEnvelope.JsonOptions)!;

        snapshot.Title.ShouldBe("T");
        snapshot.Sequence.ShouldBeNull();
    }
}
