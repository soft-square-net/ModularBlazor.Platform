---
title: Image, video, term and date values
description: The image field, the video player with ad breaks, vocabulary terms, default values, date formats, file previews, value widths and the Recipe starter.
---

These are the newer parts of the [content editor](/modules/dynamic-fields/) and field builder. Conditions and checks are
in [Field rules](/modules/dynamic-fields/field-rules/).

## Image field

An image is a file plus the words that describe it. In the builder's **Values** step, **Add an image (with alt text,
description and keywords)** adds `image` (Asset, images only), `imageAlt` (up to 250 characters, required while the image
is set), `imageDescription` (up to 1000) and `imageKeywords`. A field that already has a plain image (a new post has one)
gets the texts instead of a second image; the widget can also be chosen on an existing single Asset value.

The form shows one card with **Edit image…** and **Remove**. Edit opens `Module.DynamicFields/edit-image`: choose from the
library, upload (images up to 25 MB, through `Module.Storage/save-file`), and fill the texts. Without Media, Storage or
Keywords the file id is typed and keywords are typed words. Published pages can only show files in public folders.

The value stays a plain file id with ordinary text values, so Media's texts, version pins, withdrawals, translation and
rules apply. The alt text becomes the image's `alt`, and the JSON-LD `ImageObject` gets `description` and `keywords`.
The starter `block.image` has `alt`, `description` and `keywords`; an installed library gets the two new values with a
starter update. Reference: the module's `docs/image-field.md`.

## Video field and ad breaks

A single video value takes the **video player** widget by default: a preview, **Choose** and **Ad breaks…**, which opens
the [video editor](/guides/mudtail-video/) to place ad breaks (it does not cut or re-encode). The plan is stored in the
`adPlan` text value and goes with the video to the `video-player` display, which the starter video displays use; AMP keeps
a plain video. Starter video fields have `adPlan`. **An existing field needs that value added** to get Ad breaks. The
player needs a host with the video player in `UI.MudTail`; without it, or offline, the plain control shows. Choosing real
files through Storage has not been tested in a running app.

## Term values

A **Term** value can name the Taxonomies vocabulary (scheme) its terms come from, in **Settings**, or **Any vocabulary**
(the default, and what older fields have). Authors pick in that vocabulary's tree (`picker:term`) and see chips by name;
rules compare against a term picked in the same tree.

- Content validation refuses a term outside the vocabulary (`term-not-in-vocabulary`), and refuses the value when the
  terms cannot be read (`terms-unavailable`, for example without Taxonomies).
- Publishing the field needs Taxonomies and an existing scheme.
- The definition member is `termScheme` (JSON Schema `x-term-scheme`).

Term ids and keyword concept ids are both numbered from 1, so hosts give the renderer term names apart from keyword names
(`RenderSources.Terms`).

## Defaults and date formats

- **Default:** a value can start with one. A new content node starts at it; a saved node never does. Date and date-time
  values accept `now` (the editor's local time); other kinds take a literal checked against their limits and options.
  Lists, files, keywords and terms have no default.
- **Format:** a Date can be shown and typed as `yyyy-MM-dd`, `dd/MM/yyyy`, `MM/dd/yyyy` or `d MMM yyyy`; a DateTime as
  `yyyy-MM-dd HH:mm`, `dd/MM/yyyy HH:mm` or `MM/dd/yyyy hh:mm tt`. The stored value stays ISO 8601, so the format never
  changes what is published.

The JSON Schema carries a literal default as `default`, `now` as `x-default` and the format as `x-format`. How pages show
a date is a separate display setting (see [Displays](/modules/dynamic-fields/displays/#nodes)).

## File previews and value widths

- Image and video values show a **preview** under the field. Where the field has the `aspect` style, the ratio can be
  chosen beside the preview, which is cropped to it (the base ratio only, not per breakpoint). A file Storage cannot
  answer for shows a placeholder. The preview loads the original file.
- A value can have a **width** of 1 to 12 columns (the builder offers full row, two thirds, half, third, quarter), so
  short values sit side by side. The editor goes by its own width: under 640 px thirds and quarters take half, under
  400 px everything stacks. Widths affect the editor only, never published pages.

## Recipe starter

The starter library has **`post.recipe`**, a root post kind of schema.org type `Recipe` with URL prefix `recipes`. It has
every post's values (the headline published as `name`, the section as `genre`) plus `prepTime`, `cookTime`, `totalTime`,
`recipeYield`, `recipeCategory`, `recipeCuisine` and the required `recipeIngredient` and `recipeInstructions`. The times
are ISO 8601 durations; they go into JSON-LD but are not shown on the page yet. It has not been tested against Google's
Rich Results test.
