using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;

namespace soft.square.net.WebApi.Tests.Tenancy;

/// <summary>How the tenant store writes host names to the engines that keep them in one column. No database is opened.</summary>
public sealed class TenantStoreHostsTests
{
    [Theory]
    [InlineData(DatabaseProvider.SqlServer)]
    [InlineData(DatabaseProvider.MySql)]
    [InlineData(DatabaseProvider.Oracle)]
    public void Host_names_read_back_as_they_were_written(DatabaseProvider provider)
    {
        var options = new DbContextOptionsBuilder<TenantStoreDbContext>();
        TenantStoreDbContext.Configure(options, new DatabaseServer("TenantStore", provider, "Server=unused;User Id=unused"));
        using var db = new TenantStoreDbContext(options.Options);
        var converter = db.Model.FindEntityType(typeof(TenantRecord))!.FindProperty(nameof(TenantRecord.Hosts))!
            .GetTypeMapping().Converter!;

        foreach (var hosts in new List<string>[] { [], ["a.example"], ["a.example", "b.example"] })
        {
            var stored = (string)converter.ConvertToProvider(hosts)!;
            ((List<string>)converter.ConvertFromProvider(stored)!).ShouldBe(hosts);
            // Oracle reads "" as NULL, which the column refuses.
            if (provider == DatabaseProvider.Oracle) stored.ShouldNotBeEmpty();
        }
    }
}
