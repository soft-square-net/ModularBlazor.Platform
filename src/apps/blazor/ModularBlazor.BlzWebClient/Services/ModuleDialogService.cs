using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.ModularBlazor.BlzWebClient.Components;
using soft.square.net.ModularBlazor.BlzWebClient.Services.Decisions;
using soft.square.net.Share.All;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// The host's <see cref="IModuleDialogs"/>: finds the module that owns a dialog id in the user's catalog, loads it like
/// a page would, keeps its styles and scripts on the page while the dialog is open, and hands the open dialogs to
/// <c>ModuleDialogHost</c> (rendered once, in App.razor) to show. Dialogs stack: one may open another. A dialog opened
/// with <see cref="DialogOptions.Window"/> (or whose [ClientDialog] prefers it) is a non-modal MudTail window instead:
/// any number may be open beside the page and each other.
/// </summary>
public sealed class ModuleDialogService : IModuleDialogs, IDisposable
{
    private readonly ModuleManager _modules;
    private readonly ActiveModuleService _active;
    private readonly NavigationManager _navigation;
    private readonly IStringLocalizerFactory _texts;
    private readonly IUserPermissions? _permissions;
    private readonly List<OpenDialog> _open = [];

    public ModuleDialogService(ModuleManager modules, ActiveModuleService active, NavigationManager navigation,
        IStringLocalizerFactory texts, IUserPermissions? permissions = null)
    {
        _modules = modules;
        _active = active;
        _navigation = navigation;
        _texts = texts;
        _permissions = permissions;
        // The page that opened a dialog is gone: its caller gets "canceled".
        _navigation.LocationChanged += CancelAllOnNavigation;
    }

    /// <summary>The open dialogs and windows, in opening order.</summary>
    public IReadOnlyList<OpenDialog> Open => _open;

    /// <summary>The open modal dialogs, the topmost last.</summary>
    public IReadOnlyList<OpenDialog> Modals => _open.Where(d => !d.IsWindow).ToList();

    /// <summary>The open windows, in opening order (their stacking order is MudTail's).</summary>
    public IReadOnlyList<OpenDialog> Windows => _open.Where(d => d.IsWindow).ToList();

    /// <summary>Raised when a dialog opens or closes.</summary>
    public event Action? Changed;

    /// <summary>
    /// The host's own dialogs, which any module may open like a module's: no module to load, and no entry in a catalog.
    /// What the person may see in one is decided by the API it reads.
    /// </summary>
    private static readonly Dictionary<string, (Type Component, ClientDialogAttribute Info)> HostDialogs =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [DecisionRef.DialogId] = (typeof(Components.DecisionDialog),
                new ClientDialogAttribute(DecisionRef.DialogId) { Title = "A decision", MaxWidth = "560px" }),
            // The fallback user picker: tenant members by name. A module that provides picker:user (Organization) wins.
            [UserPickerDialog.DialogId] = (typeof(UserPickerDialog),
                new ClientDialogAttribute(UserPickerDialog.DialogId) { Title = "Choose a person", MaxWidth = "560px", Provides = [PickerCapabilities.User] }),
            // Theme colors and fonts (typed style values): the platform's pickers; a module that provides the capability wins.
            [ColorPickerDialog.DialogId] = (typeof(ColorPickerDialog),
                new ClientDialogAttribute(ColorPickerDialog.DialogId) { Title = "Choose a color", MaxWidth = "640px", Provides = [PickerCapabilities.Color] }),
            [FontPickerDialog.DialogId] = (typeof(FontPickerDialog),
                new ClientDialogAttribute(FontPickerDialog.DialogId) { Title = "Choose a font", MaxWidth = "560px", Provides = [PickerCapabilities.Font] })
        };

    public bool IsAvailable(string dialogId)
        => HostDialogs.ContainsKey(dialogId)
           || (DialogIds.ModuleOf(dialogId) is { } moduleId && _modules.GetDescriptor(moduleId) is { } module
               // A module listed by an older server has no dialog list: any id under it may exist.
               && (module.Dialogs.Length == 0 || module.Dialogs.Any(d => string.Equals(d.Id, dialogId, StringComparison.OrdinalIgnoreCase))));

    /// <summary>
    /// The catalog's dialogs that provide <paramref name="capability"/> and that the user may be offered, then the host's
    /// own (fallbacks, which any module's provider replaces): <see cref="DialogProviders.Order"/>.
    /// </summary>
    public IReadOnlyList<ModuleDialogInfo> FindProviders(string capability) =>
        DialogProviders.Order(capability, _modules.Catalog.SelectMany(m => m.Dialogs),
            // The host's own titles are in its language files, as when such a dialog is open.
            HostDialogs.Select(h => new ModuleDialogInfo(h.Key, _texts.Create(h.Value.Component)[h.Value.Info.Title!], h.Value.Info.Provides)),
            _permissions);

    public string? FindProvider(string capability) => FindProviders(capability).FirstOrDefault()?.Id;

    public async Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dialogId);
        if (HostDialogs.TryGetValue(dialogId, out var own))
        {
            // A click beside it would throw away what the person typed: unless asked otherwise, only its buttons and Escape close it.
            var resolved = DialogOptions.Resolve(options, own.Info) with { CloseOnOverlayClick = options?.CloseOnOverlayClick ?? false };
            return await RunAsync(new OpenDialog(dialogId, DialogIds.ModuleOf(dialogId)!, own.Component,
                DialogResult.ToJson(parameters), resolved), cancellationToken);
        }

        var moduleId = DialogIds.ModuleOf(dialogId)
            ?? throw new ModuleDialogException($"'{dialogId}' is not a dialog id: use \"{{module id}}/{{name}}\".");

        // The catalog is the user's own (roles and tenant applied by the server): a module that is not in it is not
        // available to this user, so neither are its dialogs.
        if (_modules.GetDescriptor(moduleId) is null)
            throw new ModuleDialogException($"Dialog '{dialogId}' is not available: module '{moduleId}' is not installed or not open to you.");

        try
        {
            await _modules.EnsureLoadedAsync(moduleId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return DialogResult.Cancel();
        }
        catch (Exception ex)
        {
            throw new ModuleDialogException($"Dialog '{dialogId}': module '{moduleId}' could not be loaded ({ex.Message}).", ex);
        }

        var (type, info) = _modules.ResolveDialog(dialogId)
            ?? throw new ModuleDialogException($"Module '{moduleId}' has no dialog '{dialogId}'.");

        var dialog = new OpenDialog(dialogId, moduleId, type, DialogResult.ToJson(parameters), DialogOptions.Resolve(options, info));

        await _active.HoldAsync(moduleId); // the dialog's module styles, even on another module's page
        try
        {
            return await RunAsync(dialog, cancellationToken);
        }
        finally
        {
            await _active.ReleaseAsync(moduleId);
        }
    }

    /// <summary>Shows a dialog until it closes.</summary>
    private async Task<DialogResult> RunAsync(OpenDialog dialog, CancellationToken cancellationToken)
    {
        _open.Add(dialog);
        Changed?.Invoke();

        await using var registration = cancellationToken.Register(dialog.Cancel);
        try
        {
            return await dialog.Result;
        }
        finally
        {
            _open.Remove(dialog);
            Changed?.Invoke();
        }
    }

    private void CancelAllOnNavigation(object? sender, LocationChangedEventArgs e)
    {
        // Windows that stand on their own stay; everything else belonged to the page that is gone.
        foreach (var dialog in _open.Where(d => d.Options.Window?.StayOpenOnNavigation != true).ToList()) dialog.Cancel();
    }

    public void Dispose()
    {
        _navigation.LocationChanged -= CancelAllOnNavigation;
        foreach (var dialog in _open.ToList()) dialog.Cancel();
    }

    /// <summary>One open dialog: what the host renders, and the reference the dialog component closes itself with.</summary>
    public sealed class OpenDialog(string id, string moduleId, Type component, JsonElement? parameters, DialogOptions options)
        : IDialogReference
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        private readonly TaskCompletionSource<DialogResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Id { get; } = id;
        public string ModuleId { get; } = moduleId;
        public Type Component { get; } = component;
        public DialogOptions Options { get; } = options;
        public JsonElement? Parameters { get; } = parameters;

        /// <summary>A unique key for rendering (the same dialog id may be open twice).</summary>
        public Guid Key { get; } = Guid.NewGuid();

        /// <summary>Whether it shows as a non-modal window rather than a modal dialog.</summary>
        public bool IsWindow => Options.Window is not null;

        internal Task<DialogResult> Result => _result.Task;

        public T? GetParameters<T>() => Parameters is { } json ? json.Deserialize<T>(Json) : default;

        public void Close(object? data = null) => _result.TrySetResult(DialogResult.Ok(data));

        public void Cancel() => _result.TrySetResult(DialogResult.Cancel());
    }
}
