---
title: Studio handles
description: IStudioHandles lets another module's dock panel reach the open studio session (view, culture, selection, problems) and apply a layout as one Undo step.
sidebar:
  order: 15
---

[Studio panels](/guides/studio-panels/) let a module add a pane to another module's studio. **Studio handles** let that
pane act on what the studio has open: the AI Assistant reads the problems of the selected part and suggests a layout;
Search's "Related" places a block of related posts. The pane does not reference the studio's module: both use the
contract in `ModularBlazor.Abstractions`.

```csharp
@inject IStudioHandles StudioHandles
[Parameter] public ContributionContext? Context { get; set; }   // the studio's context, e.g. content.post = 42

var studio = StudioHandles.Find("contentdesigner", Context!.Value);
if (studio is null) return;                          // the studio has not opened the item yet

var result = await studio.ApplyLayoutAsync(studio.View,
    [StudioLayoutOp.Hide("byline"), StudioLayoutOp.Token("headline", "color", "accent")],
    new StudioLayoutOptions { Label = "Apply suggested layout", Source = "Module.Ai", BaseRevision = suggestion.Revision });

if (!result.Applied) Snackbar.Add(result.Reason);    // forbidden, stale, invalid, unsupported or busy
```

## What a handle shows

| Member | Meaning |
|---|---|
| `Studio`, `ContextKey`, `ContextValue` | `contentdesigner`, `content.post`, `42` |
| `View` | The view being designed: `StudioViews.Desktop`, `Tablet`, `Mobile`, `Amp` |
| `Culture` | The culture of the content shown (`ar`, `en`): the post's language or translation, **not** the UI's |
| `Selection` | The selected part's id, or null |
| `Revision` | Grows with every change of the design (an edit, Undo, Redo, a reload) |
| `Changed` | The view, culture, selection, design or problems changed |
| `Problems(selection?)` | Problems and warnings, kept apart by `Severity` (`Problem` blocks publishing, `Warning` does not), with the part, a path and their source (`check` or `content`) |

## What a panel may do

| Member | Meaning |
|---|---|
| `ApplyLayoutAsync(view, ops, options)` | Applies the operations to a view as **one Undo step**, all or nothing |
| `Select(partId)` | Selects a part (null clears); false when the design has no such part |
| `CheckAsync()` | Runs the studio's check; `Problems` then holds the result |

The operations are a small, open vocabulary (`StudioLayoutOps`):

| Kind | Fields |
|---|---|
| `move` | `Target`, `Parent`, `Index` |
| `hide`, `show` | `Target` (in this view only) |
| `span` | `Target`, `Value` = columns |
| `token` | `Target`, `Value` = `{ property, token }`: one of the theme's pinned tokens, never a raw value |
| `insert` | `Parent`, `Index`, `Value` = the new part (e.g. `{ template, data }`) |
| `remove` | `Target` |

A refused call changes nothing and returns `StudioLayoutResult.Refused(code, reason)`:

| Code | When |
|---|---|
| `forbidden` | The user may not arrange this item |
| `stale` | The design changed since `BaseRevision` (the suggestion was made on an older design) |
| `invalid` | An operation does not fit the design (an unknown part, a token that is not pinned) |
| `unsupported` | The studio does not know the operation or the view |
| `busy` | The studio is saving or loading |

**Values are not on the handle.** Text, SEO and dates are saved through the content's own API, with its rights and
version (as the Studio's in-place editing does), never through the design's Undo.

## For a studio

A studio registers a handle for each item it opens and disposes the registration when the item closes:

```csharp
_registration = StudioHandles.Register(new StudioSessionHandle(session));   // implements IStudioHandle
...
_registration.Dispose();
```

Registering the same studio and item again replaces the old handle. The host's registry (`StudioHandleRegistry`) is per
browser tab. The Content Designer implements the handle on its `StudioSession` in its own release (C1).

## Testing

`StudioHandleDouble` (namespace `ModularBlazor.Abstractions.Shell.Testing`) stands in for a studio: it records each
applied call as one Undo step, checks part ids you give it, refuses when told, and lets a test set the view, culture,
selection and problems.

```csharp
var studio = new StudioHandleDouble("contentdesigner", "content.post", "42") { Parts = { "root", "byline" } };
var registry = new StudioHandleRegistry();
registry.Register(studio);
// ... render the panel and press Apply ...
studio.Applied.Single().Ops.ShouldContain(StudioLayoutOp.Hide("byline"));
studio.UndoLabels.ShouldBe(["Apply suggested layout"]);
studio.CanArrange = false;   // the next call is refused as forbidden
```
