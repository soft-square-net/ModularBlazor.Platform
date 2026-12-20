---
title: Open with
description: A module registers a file handler (file types, verb, dialog, permission); the File Browser lists the handlers for a file and opens one in a window.
sidebar:
  order: 14
---

The Storage File Browser is where files live. Other modules open those files: an image editor edits a picture, Media
describes it, an office editor opens a document. Each of them declares a **file handler**, and the File Browser asks the
**"open with" registry** (`IFileHandlers`) which handlers take a file. It needs no reference to them, and their modules
are downloaded only when a handler is opened.

```mermaid
sequenceDiagram
    participant M as Module.Media (handler)
    participant S as Server catalog
    participant F as File Browser (Module.Storage)
    participant H as Host (IModuleDialogs)
    M->>S: upload: [assembly: FileHandler(...)] read from metadata
    S->>F: manifest, without handlers the user may not use
    F->>F: IFileHandlers.For(file)
    F->>H: OpenAsync(handler, file): its dialog, in a window
    H->>M: load the module, show the dialog with the file
```

## Declare a handler

A handler is one of your module's dialogs (`[ClientDialog]`) plus an assembly attribute:

```csharp title="Module.Media/AssemblyInfo.cs"
[assembly: FileHandler("describe", "Describe", "Module.Media/describe",
    Verb = FileVerbs.Describe,
    MimeTypes = new[] { "image/*", "video/*", "application/pdf" },
    Extensions = new[] { ".jpg", ".png", ".webp", ".mp4", ".pdf" },
    Permissions = new[] { "media.items.write" },
    Icon = "tag",
    Priority = 10)]
```

| Argument | Meaning |
|---|---|
| id | Local to the module; listed as `{moduleId}:{id}` |
| title | The menu label in English; the module's i18n files translate it (key = the title) |
| dialog | One of the module's own dialogs, `{moduleId}/{name}`. It opens as a window unless the caller says otherwise |
| `Verb` | `FileVerbs.View` (the default), `Edit` or `Describe` |
| `MimeTypes` | `type/subtype`, `type/*`, or `*/*` for a file of any type. A file matches when its MIME type **or** its extension matches |
| `Extensions` | `.png` (the dot is added when missing), for files whose MIME type is unknown or generic |
| `Permissions` | The user needs any one of them to be offered the handler. The server leaves it out of the user's catalog otherwise |
| `Icon` | A Lucide icon name |
| `Priority` | Higher first (-1000..1000, default 0): a specific editor above a generic viewer |
| `Multiple` | The handler takes several files at once (keywords to add to all the selected photos). Default false: one file |

The server checks each handler when the module is uploaded. A handler whose dialog is not one of the module's own,
with an unknown verb, or with no valid MIME type and no extension is left out, and the upload shows a warning.

Handlers are read when a package is uploaded, and an unchanged package is not read again. After updating a host to one
that accepts `*/*`, upload the packages that declare it (Media and Storage) again, or ship their next build.

## The dialog

The dialog receives `FileHandlerParameters` and reads the file through the API of its source, which checks the user's
rights again:

```razor
@attribute [ClientDialog("Module.Media/describe", Title = "Describe", Window = true, WindowWidth = "900px", WindowHeight = "70vh")]
@code {
    [CascadingParameter] public IDialogReference Dialog { get; set; } = default!;
    FileHandlerParameters? _p;

    protected override void OnInitialized() => _p = Dialog.GetParameters<FileHandlerParameters>();
    // _p.File: Id, Name, MimeType, Size, Version, Source ("storage"); _p.Verb: "describe"
    // A Multiple handler opened with several files: _p.Files holds them all (_p.File is the first); _p.All works for both

    void Saved(string? version) => Dialog.Close(new FileHandlerResult(Changed: true, Version: version));
}
```

A handler that changes the file closes with `FileHandlerResult` so the File Browser can refresh; a viewer closes with
nothing.

## Use the registry (the File Browser)

```csharp
@inject IFileHandlers FileHandlers

var file = new FileRef(item.Id, item.Name, item.MimeType, item.Size, item.Version);

// "Open with" menu, best first, grouped by verb
foreach (var handler in FileHandlers.For(file))
    menu.Add(handler.LocalTitle, handler.Icon, () => FileHandlers.OpenAsync(handler, file));

// double-click: the best View handler
if (FileHandlers.Default(file) is { } view) _ = FileHandlers.OpenAsync(view, file);
```

| Member | What it does |
|---|---|
| `For(file, verb?)` | The handlers that take the file, best first: priority (higher first), then verb (View, Edit, Describe), module id, id. Handlers whose permissions the user holds none of are left out |
| `Default(file, verb = View)` | The best handler of a verb, or null |
| `OpenAsync(handler, file, options?)` | Opens the handler's dialog with the file through `IModuleDialogs`: a window that stays open on navigation, unless you pass options (`new DialogOptions { Window = WindowOptions.Modal }` for a modal dialog) |
| `All(verb?)` | Every handler the user may use, whatever the file, in the same order. For a menu that is made once and then shown or hidden per file with `FileHandlerInfo.Matches` (MudTail's explorer works so) |
| `For(files, verb?)` | The handlers that take several files at once: `Multiple` handlers that match every one of them |
| `OpenAsync(handler, files, options?)` | Opens several files with a `Multiple` handler (its dialog gets `Files`); several files for a one-file handler throw `ArgumentException` |
| `Changed` | The list may have changed (sign-in, modules, permissions) |

Matching is in `FileHandlerInfo.Matches` and `FileHandlerInfo.For` (Share.All), so a server can use the same rules.

## Who registers what

| Phase | Module | Handler |
|---|---|---|
| S2 | Storage | MudTail's image editor (`Edit`, JPEG, PNG, WebP), saving a new version; the focal point of an image's renditions (`Describe`); the office editor, Collabora Online over WOPI (`Edit` and `View`, documents, spreadsheets, presentations) |
| MD1 | Media | `Describe` (any file, `Multiple`) |

The File Browser checks the file's own access list as well: a `View` handler needs the right to read the file, an
`Edit` handler the right to write it, and neither is offered for a file that is not virus-checked yet.

## Testing

`FileHandlerRegistry` is the registry over any list of handlers; give it a fake `IModuleDialogs` to check what a page
opens:

```csharp
var registry = new FileHandlerRegistry(() => handlers, fakeDialogs, fakePermissions);
registry.For(new FileRef("42", "photo.png", "image/png")).ShouldNotBeEmpty();
```
