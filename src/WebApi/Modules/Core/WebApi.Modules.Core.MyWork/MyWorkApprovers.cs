using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.SharedKernel;

namespace soft.square.net.WebApi.Modules.Core.MyWork;

/// <summary>One scope of a waiting decision's <see cref="ApproverRule"/>, so the list can be queried by what a user holds.</summary>
public sealed class WorkItemApproverScope : ITenantOwned
{
    public Guid Id { get; set; }
    public string TenantId { get; set; } = "";
    public string Module { get; set; } = "";
    public string Type { get; set; } = "";
    public string ItemId { get; set; } = "";

    /// <summary>The scope's level, 0 the nearest.</summary>
    public int Level { get; set; }

    /// <summary>In lowercase: scopes are compared without case.</summary>
    public string Scope { get; set; } = "";
}

/// <summary>A person already told that an open decision waits for them as an approver: they are told once.</summary>
public sealed class WorkItemAlert : ITenantOwned
{
    public Guid Id { get; set; }
    public string TenantId { get; set; } = "";
    public string Module { get; set; } = "";
    public string Type { get; set; } = "";
    public string ItemId { get; set; } = "";
    public string UserId { get; set; } = "";
}

/// <summary>How an <see cref="ApproverRule"/> is kept: its scopes as rows, the rest on the item.</summary>
internal static class StoredApprovers
{
    private const char Separator = '\n';

    public static readonly string Kind = nameof(WorkItemAssigneeKind.Approvers).ToLowerInvariant();

    /// <summary>A user id as <see cref="WorkItemEntry.ApproverExcluded"/> holds it, between separators.</summary>
    public static string Marker(string userId) => $"{Separator}{userId.ToLowerInvariant()}{Separator}";

    public static string? Excluded(ApproverRule rule) =>
        rule.Excluded.Count == 0 ? null : Separator + string.Join(Separator, rule.Excluded.Select(u => u.ToLowerInvariant())) + Separator;

    public static IEnumerable<WorkItemApproverScope> Rows(string tenantId, WorkItemRef item, ApproverRule rule) =>
        rule.Levels.SelectMany((level, index) => level
            .Select(scope => scope.ToLowerInvariant()).Distinct(StringComparer.Ordinal)
            .Select(scope => new WorkItemApproverScope
            {
                Id = Guid.NewGuid(), TenantId = tenantId, Module = item.Module, Type = item.Type, ItemId = item.Id,
                Level = index, Scope = scope
            }));

    /// <summary>The rule of an item from its row and scope rows; null when it has none that can be used.</summary>
    public static ApproverRule? Read(WorkItemEntry row, IEnumerable<WorkItemApproverScope> scopes)
    {
        if (row.AssigneeKind != Kind || row.AssigneeId is not { } permission) return null;
        var levels = scopes.GroupBy(s => s.Level).OrderBy(g => g.Key)
            .Select(g => (IReadOnlyList<string>)[.. g.Select(s => s.Scope).Order(StringComparer.Ordinal)]).ToArray();
        var rule = new ApproverRule(permission, levels)
        {
            Named = row.ApproverNamed,
            Excluded = row.ApproverExcluded?.Split(Separator, StringSplitOptions.RemoveEmptyEntries) ?? []
        };
        return rule.IsValid() ? rule : null;
    }

    public static bool Same(ApproverRule? a, ApproverRule? b) =>
        a is null || b is null
            ? a is null && b is null
            : a.Permission == b.Permission && a.Named == b.Named
              && a.Excluded.SequenceEqual(b.Excluded, StringComparer.OrdinalIgnoreCase)
              && a.Levels.Count == b.Levels.Count
              && a.Levels.Zip(b.Levels).All(p => p.First.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(p.Second));

    public static IQueryable<WorkItemApproverScope> Of(this DbSet<WorkItemApproverScope> rows, WorkItemRef item) =>
        rows.Where(s => s.Module == item.Module && s.Type == item.Type && s.ItemId == item.Id);

    public static IQueryable<WorkItemAlert> Of(this DbSet<WorkItemAlert> rows, WorkItemRef item) =>
        rows.Where(s => s.Module == item.Module && s.Type == item.Type && s.ItemId == item.Id);
}
