using soft.square.net.Share.All;

namespace soft.square.net.ModularBlazor.Abstractions.Files;

/// <summary>
/// Declares a file handler: an "Open with" entry the File Browser (Module.Storage) offers for some file types, opened as
/// one of the module's own dialogs (<see cref="ClientDialogAttribute"/>), which receives the file as
/// <see cref="FileHandlerParameters"/>. Read from the module's metadata when it is uploaded (no code is run), so the
/// entry shows before the module is downloaded:
/// <code>
/// [assembly: FileHandler("edit-image", "Edit image", "Module.Storage/image-editor",
///     Verb = FileVerbs.Edit, MimeTypes = new[] { "image/png", "image/jpeg", "image/webp" }, Extensions = new[] { ".png", ".jpg", ".webp" },
///     Permissions = new[] { "storage.files.write" }, Icon = "image", Priority = 100)]
/// </code>
/// The title is English; the module's i18n files translate it (key = the title).
/// </summary>
/// <param name="id">Local to the module (letters, digits, '-', '_', '.'); listed as "{moduleId}:{id}".</param>
/// <param name="title">The menu label ("Edit image").</param>
/// <param name="dialog">The module's dialog that opens the file, "{moduleId}/{name}".</param>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class FileHandlerAttribute(string id, string title, string dialog) : Attribute
{
    public string Id { get; } = id;
    public string Title { get; } = title;
    public string Dialog { get; } = dialog;

    /// <summary>One of <see cref="FileVerbs"/> (<c>view</c> by default).</summary>
    public string Verb { get; set; } = FileVerbs.View;

    /// <summary>"type/subtype" or "type/*". A file matches when its MIME type or its extension matches.</summary>
    public string[] MimeTypes { get; set; } = [];

    /// <summary>".png" (the dot is added when missing). Used when a file's MIME type is unknown or generic.</summary>
    public string[] Extensions { get; set; } = [];

    /// <summary>The user needs any one of them to be offered the handler. None: everyone who gets the module.</summary>
    public string[] Permissions { get; set; } = [];

    /// <summary>An icon name (Lucide, e.g. "image").</summary>
    public string? Icon { get; set; }

    /// <summary>Higher first (-1000..1000, default 0): a specific editor above a generic viewer.</summary>
    public int Priority { get; set; }
}

/// <summary>
/// The file a handler opens, as the File Browser knows it. It travels as JSON; the handler's dialog reads the file through
/// the API named by <see cref="Source"/>, which checks the user's rights again.
/// </summary>
/// <param name="Id">The file's id in its source (Storage's item id).</param>
/// <param name="Name">The file name with its extension ("photo.jpg").</param>
/// <param name="MimeType">"image/jpeg"; null when unknown (the extension decides).</param>
/// <param name="Size">Bytes, when known.</param>
/// <param name="Version">The file version shown, when the source keeps versions (Storage S1); null: the current one.</param>
/// <param name="Source">The module that keeps the file: <see cref="FileSources.Storage"/> unless another module lists files.</param>
public sealed record FileRef(string Id, string Name, string? MimeType = null, long? Size = null, string? Version = null,
    string Source = FileSources.Storage);

/// <summary>Who keeps a file (<see cref="FileRef.Source"/>).</summary>
public static class FileSources
{
    public const string Storage = "storage";
}

/// <summary>
/// What a file handler's dialog is opened with (web JSON: <c>{ file: { id, name, mimeType, size, version, source }, verb }</c>).
/// Read it with <c>Dialog.GetParameters&lt;FileHandlerParameters&gt;()</c>. A handler that saves closes with
/// <see cref="FileHandlerResult"/>.
/// </summary>
public sealed record FileHandlerParameters(FileRef File, string Verb);

/// <summary>
/// What a handler's dialog may close with, so the File Browser can refresh: <c>{ changed, version }</c>. A viewer closes
/// with nothing.
/// </summary>
/// <param name="Changed">The file (or what is known about it) changed.</param>
/// <param name="Version">The new version, when a save made one.</param>
public sealed record FileHandlerResult(bool Changed, string? Version = null);

/// <summary>
/// The "open with" registry: the file handlers in the signed-in user's catalog (<see cref="FileHandlerAttribute"/>), for a
/// File Browser and any page that shows files. Read from the catalog: no module is loaded until a handler is opened.
/// <code>
/// foreach (var h in FileHandlers.For(file)) menu.Add(h.LocalTitle, () => FileHandlers.OpenAsync(h, file));
/// if (FileHandlers.Default(file) is { } view) await FileHandlers.OpenAsync(view, file); // double-click
/// </code>
/// </summary>
public interface IFileHandlers
{
    /// <summary>
    /// The handlers that take the file (its MIME type or extension), best first: priority (higher first), then verb
    /// (View, Edit, Describe), module id, id. With <paramref name="verb"/>: only that verb's. Handlers whose permissions the
    /// user holds none of are left out (the server leaves them out of the catalog too).
    /// </summary>
    IReadOnlyList<FileHandlerInfo> For(FileRef file, string? verb = null);

    /// <summary>The best handler of a verb (View by default) for the file, or null.</summary>
    FileHandlerInfo? Default(FileRef file, string verb = FileVerbs.View) => For(file, verb).FirstOrDefault();

    /// <summary>
    /// Opens the file with the handler: its dialog, through <see cref="IModuleDialogs"/>, with
    /// <see cref="FileHandlerParameters"/>, as a window unless <paramref name="options"/> say otherwise (a window that
    /// stays open on navigation). Completes when the dialog closes; a caller that does not need the result need not await it.
    /// </summary>
    Task<DialogResult> OpenAsync(FileHandlerInfo handler, FileRef file, DialogOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>Raised when the list may have changed: sign-in, sign-out, a module installed or removed, permissions.</summary>
    event Action? Changed;
}

/// <summary>The window a handler opens in when the caller gives no options.</summary>
public static class FileHandlerWindows
{
    /// <summary>A window that stays open on navigation (an editor or viewer stands on its own).</summary>
    public static DialogOptions Default { get; } = new() { Window = new WindowOptions { StayOpenOnNavigation = true } };
}

/// <summary>
/// An <see cref="IFileHandlers"/> over a list of handlers: the host's, over the user's catalog, and a test's, over handlers
/// it makes up (with a fake <see cref="IModuleDialogs"/>). Call <see cref="NotifyChanged"/> when the list changes.
/// </summary>
/// <param name="handlers">The handlers, read on every call (the catalog may change).</param>
/// <param name="dialogs">Opens a handler's dialog.</param>
/// <param name="permissions">The user's permissions; null: not checked (the server has filtered the catalog).</param>
public class FileHandlerRegistry(Func<IEnumerable<FileHandlerInfo>> handlers, IModuleDialogs dialogs, Shell.IUserPermissions? permissions = null)
    : IFileHandlers
{
    public IReadOnlyList<FileHandlerInfo> For(FileRef file, string? verb = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        return FileHandlerInfo.For(handlers(), file.MimeType, file.Name, verb,
            permissions is null ? null : needed => permissions.IsLoaded && permissions.HasAny(needed));
    }

    public FileHandlerInfo? Default(FileRef file, string verb = FileVerbs.View) => For(file, verb).FirstOrDefault();

    public Task<DialogResult> OpenAsync(FileHandlerInfo handler, FileRef file, DialogOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(file);
        return dialogs.ShowAsync(handler.Dialog, new FileHandlerParameters(file, handler.Verb), options ?? FileHandlerWindows.Default, cancellationToken);
    }

    public event Action? Changed;

    /// <summary>Raises <see cref="Changed"/>.</summary>
    public void NotifyChanged() => Changed?.Invoke();
}
