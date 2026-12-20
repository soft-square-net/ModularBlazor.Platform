using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace soft.square.net.ModularBlazor.Abstractions.MudTail;

/// <summary>
/// The common part of the calendars: installs one of MudTail's plugins (UI.MudTail's <c>ensurePlugin</c>), creates its
/// component in the host element, forwards what the page changed and disposes it with the page.
/// </summary>
public abstract class MudTailPluginComponent : ComponentBase, IAsyncDisposable
{
    [Inject] private MudTailRuntime MudTail { get; set; } = default!;

    /// <summary>Other attributes for the host element (class, id, data-*).</summary>
    [Parameter(CaptureUnmatchedValues = true)] public IDictionary<string, object>? AdditionalAttributes { get; set; }

    /// <summary>The element the component is drawn in. Blazor renders it empty.</summary>
    protected ElementReference Host;

    /// <summary>MudTail or the plugin is not there; the component says so instead.</summary>
    protected bool Unavailable { get; private set; }

    /// <summary>The JavaScript component, once created.</summary>
    protected IJSObjectReference? Handle { get; private set; }

    private DotNetObjectReference<MudTailPluginComponent>? _self;
    private bool _disposed;

    /// <summary>The plugin's name, which is also its component's.</summary>
    private protected abstract string Plugin { get; }

    /// <summary>The options to create the component with.</summary>
    private protected abstract Dictionary<string, object?> Options();

    /// <summary>Sends the component what the page changed since it was last told.</summary>
    private protected abstract Task PushChangesAsync();

    /// <summary>Handles an event of the component.</summary>
    private protected abstract Task OnEventAsync(string name, JsonElement payload);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender) await CreateAsync();
        else if (Handle is not null)
        {
            try { await PushChangesAsync(); }
            catch (JSDisconnectedException) { }
        }
    }

    private async Task CreateAsync()
    {
        var runtime = await MudTail.GetAsync();
        if (runtime is null)
        {
            ShowUnavailable();
            return;
        }

        try
        {
            await runtime.InvokeVoidAsync("ensurePlugin", Plugin);
        }
        catch (JSException e)
        {
            Console.Error.WriteLine($"[{GetType().Name}] {e.Message}");
            ShowUnavailable();
            return;
        }
        if (_disposed) return;

        _self = DotNetObjectReference.Create(this);
        var handle = await runtime.InvokeAsync<IJSObjectReference>("create", Plugin, Host, Options(), _self);
        if (_disposed)
        {
            await DisposeHandleAsync(handle);
            return;
        }
        Handle = handle;
        await PushChangesAsync(); // parameters changed while the component was being created
    }

    private void ShowUnavailable()
    {
        Unavailable = true;
        StateHasChanged();
    }

    /// <summary>MudTail calls this; pages use the component's own event callbacks.</summary>
    [JSInvokable]
    public async Task OnMudEvent(string name, JsonElement payload)
    {
        if (_disposed) return;
        try
        {
            await OnEventAsync(name, payload);
        }
        catch (Exception e) // MudTail drops what a callback throws, so report it like any other component's
        {
            await DispatchExceptionAsync(e);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        if (Handle is { } handle)
        {
            Handle = null;
            await DisposeHandleAsync(handle);
        }
        _self?.Dispose();
        GC.SuppressFinalize(this);
    }

    private static async Task DisposeHandleAsync(IJSObjectReference handle)
    {
        try
        {
            await handle.InvokeVoidAsync("dispose");
            await handle.DisposeAsync();
        }
        catch (JSDisconnectedException) { }
        catch (JSException) { /* the runtime may already have disposed every handle */ }
    }

    private protected static string? Day(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private protected static string? Text(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private protected static DateOnly? DayOf(JsonElement element, string property) =>
        DateOnly.TryParseExact(Text(element, property), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
}
