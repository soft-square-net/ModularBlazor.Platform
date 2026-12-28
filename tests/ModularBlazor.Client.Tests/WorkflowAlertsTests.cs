using soft.square.net.ModularBlazor.BlzWebClient.Services.Decisions;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>The newsroom workflow's alerts: which live messages show, and how many at most.</summary>
public sealed class WorkflowAlertsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Only_the_workflow_alert_types_show()
    {
        var alerts = new WorkflowAlerts();

        alerts.Add("decision.requested", Now);
        alerts.Add("workflow.something-else", Now);
        alerts.Add("workflow.task-reassigned", Now);

        alerts.Shown.Select(a => a.Kind).ShouldBe(["workflow.task-reassigned"]);
    }

    [Fact]
    public void A_newer_alert_of_the_same_kind_replaces_the_older_and_only_three_stay()
    {
        var alerts = new WorkflowAlerts();
        alerts.Add("workflow.deadline-missed", Now);
        alerts.Add("workflow.deadline-missed", Now.AddMinutes(1));
        alerts.Shown.Count.ShouldBe(1);
        alerts.Shown[0].At.ShouldBe(Now.AddMinutes(1));

        alerts.Add("workflow.nobody-on-shift", Now);
        alerts.Add("workflow.task-failed", Now);
        alerts.Add("workflow.task-reassigned", Now);

        alerts.Shown.Select(a => a.Kind).ShouldBe(["workflow.nobody-on-shift", "workflow.task-failed", "workflow.task-reassigned"]);
    }

    [Fact]
    public void Every_alert_text_has_its_arabic()
    {
        var ar = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "apps", "blazor", "ModularBlazor.BlzWebClient", "i18n", "ar.json"));
        foreach (var text in WorkflowAlerts.Texts.Values) ar.ShouldContain("\"" + text + "\":");
    }
}
