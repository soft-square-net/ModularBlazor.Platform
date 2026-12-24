using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.WebApi.Data;

namespace soft.square.net.WebApi.Tests.Providers;

/// <summary>
/// A module's context runs on the module's own EF service provider (<see cref="TenantEfServices"/>). EF refuses a singleton
/// interceptor (materialization, query expression) in the context options then, so the module registers it as an
/// <see cref="IInterceptor"/> in its container and <see cref="TenantEfServices"/> puts it into every engine's provider.
/// </summary>
public sealed class TenantEfInterceptorTests
{
    private sealed class Note { public int Id { get; set; } public string Text { get; set; } = ""; }

    private sealed class NotesDb(DbContextOptions<NotesDb> options) : DbContext(options)
    {
        public DbSet<Note> Notes => Set<Note>();
    }

    private sealed class OpenNotes : IMaterializationInterceptor
    {
        public object InitializedInstance(MaterializationInterceptionData materializationData, object instance) => instance;
    }

    private static DbContextOptionsBuilder<NotesDb> Options(TenantEfServices services, DatabaseProvider provider)
    {
        var builder = new DbContextOptionsBuilder<NotesDb>();
        DatabaseProviderAdapter.For(provider).Use(builder, "Host=localhost;Database=none", "none");
        return builder.UseInternalServiceProvider(services.For(provider));
    }

    [Theory]
    [InlineData(DatabaseProvider.PostgreSql)]
    [InlineData(DatabaseProvider.SqlServer)]
    [InlineData(DatabaseProvider.MySql)]
    [InlineData(DatabaseProvider.Oracle)]
    public void AnInterceptorOfTheModuleIsInEveryEnginesProvider(DatabaseProvider provider)
    {
        var interceptor = new OpenNotes();
        using var services = new TenantEfServices(NullLoggerFactory.Instance, [interceptor]);

        using var context = new NotesDb(Options(services, provider).Options);

        context.GetService<IModel>().FindEntityType(typeof(Note)).ShouldNotBeNull(); // the provider validates its options when the context first needs it
        services.For(provider).GetServices<IInterceptor>().ShouldContain(interceptor);
    }

    [Fact]
    public void WithoutInterceptorsTheProviderIsAsBefore()
    {
        using var services = new TenantEfServices(NullLoggerFactory.Instance);

        services.For(DatabaseProvider.PostgreSql).GetServices<IInterceptor>().ShouldBeEmpty();
    }

    [Fact]
    public void ASingletonInterceptorInTheContextOptionsIsRefusedOnTheModulesProvider()
    {
        // The reason for the registration above: this is what a module that adds it in OnConfiguring gets.
        using var services = new TenantEfServices(NullLoggerFactory.Instance);
        var options = Options(services, DatabaseProvider.PostgreSql).AddInterceptors(new OpenNotes());

        var thrown = Should.Throw<InvalidOperationException>(() =>
        {
            using var context = new NotesDb(options.Options);
            context.GetService<IModel>();
        });

        thrown.Message.ShouldContain("AddInterceptors");
    }
}
