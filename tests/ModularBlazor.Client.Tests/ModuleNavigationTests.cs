using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.Share.All;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary><see cref="IModuleNavigation.EnsureModuleLoadedAsync"/> on an implementation that predates it.</summary>
public sealed class ModuleNavigationTests
{
    private sealed class OlderHost : IModuleNavigation
    {
        public IReadOnlyList<ModuleNavItem> Items => [];
        public Task LoadUserModulesAsync(string? tenantId = null) => Task.CompletedTask;
        public event Action? Changed { add { } remove { } }
    }

    [Fact]
    public async Task An_implementation_without_the_method_says_the_module_is_not_loaded()
    {
        IModuleNavigation host = new OlderHost();

        Assert.False(await host.EnsureModuleLoadedAsync("Module.DynamicFields"));
    }
}
