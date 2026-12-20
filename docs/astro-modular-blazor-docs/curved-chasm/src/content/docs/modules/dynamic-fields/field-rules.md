---
title: Field rules
description: Calculated values, visibility, locking, validation, cross-value checks and file rules on a Dynamic Fields value, and where they are applied.
---

A value of a field can carry **rules**, written without JSON on the **Rules** step of the field builder, published with
the field version, and applied the same way in the editor, on the server and by the page renderer. The full reference is
the module's `docs/field-rules.md` (and `field-rules.ar.md`). A field without rules behaves as before; there is no
migration.

## What a rule does

| Rule | Effect in the editor | Effect on the server and on pages |
| --- | --- | --- |
| **Calculated value** (a formula such as `price * seats`) | Shows the result while you type; not an input | Calculated again; what a client sent is ignored |
| **When it shows** (only when a condition holds) | Hidden until then; saving keeps what the content already held | A hidden value is not required or checked, and is left out of pages and JSON-LD |
| **When it can be changed** | Locked, with "You can change this when …" | A locked value is not required or checked |
| **Required** (optional, always, or only when …) | Marked required while the condition holds | Refused with `required` |
| **Format** (email, phone, digits, Arabic or English letters, a regular expression) | Checked on save | `pattern` |
| **Number of values** of a list; **earliest and latest day** of a date | Said under the value | `min-items`, `max-items`, `earliest`, `latest` |
| **Compared with another value** (Ends must be after Starts) | Said under the value | `after`, `before`, `greater-than`, `same-as`, `different-from` and their variants |
| **File rules** on an asset (below) | Said under the value; blocks saving | `file-type`, `file-too-small`, `file-too-large`, `image-too-narrow`, `image-too-short` |

Every check can have its own message in English and Arabic.

A condition is one or more tests of which all or any must hold. A formula names other values by key and uses
`+ - * /`, comparisons, `and`, `or`, `not`, quoted text and functions such as `concat`, `if`, `coalesce`, `sum`,
`round`, `days` and `addDays`. A formula that cannot be worked out leaves the value empty; a list cannot be calculated.

The builder shows the problems the server would refuse while you write: an unknown key, a formula error, a question that
does not fit the value's kind, a pattern that cannot be used, or values that depend on each other in a circle. Renaming
a value's key renames it in the rules too.

## Hidden values are kept

Hiding does not delete. Tick a box that hides the price and save: the stored price stays, and unticking shows it again.
A value typed into a hidden input and never saved is not stored, and a hidden **calculated** value is not kept.
Readers never see a kept value, because pages, JSON-LD, SEO defaults and the Content Designer apply the rules to what is
stored.

## File rules

An asset value can require allowed extensions, a smallest and largest file size (KB or MB; 1 KB is 1024 bytes) and a
smallest image width and height, measured on the original file. An image with no size in pixels (some SVGs) passes the
size in pixels.

A content holds only a file's id. The editor asks Storage about the file. The validate endpoints cannot read Storage, so
they take an optional `files` object from the caller (id to `name`, `size`, `width`, `height`); a file that is not
described breaks no rule. Content sends it when it publishes.

```json
{ "root": { "...": "..." }, "files": { "6f9619ff-8b86-4d11-b42d-00c04fc964ff": { "name": "cover.jpg", "size": 204800, "width": 1600, "height": 900 } } }
```

## Where rules are applied

- **The editor:** the `edit-content` dialog, the Studio's Properties panel and the builder's preview.
- **The server:** `validate`, `validate-node` and `validate-partial` under `/api/dynamicfields/content`, so Content's
  saves and publishes are checked. JSON-LD, SEO defaults and the rich-result check apply them too.
- **Pages:** `DynamicFields.Rendering` (displays, page head, JSON-LD).
- **Content Designer:** see [Field values in the Studio](/modules/content-designer/field-values/).

## Limits

- A rule relates the values of **one field** (one block, or a post's own values), never a parent's or a child's.
- A published version's JSON Schema keeps the unconditional parts only: a value with a show or change condition is not in
  `required`. The validate endpoints check the rest.
- Patterns run without backtracking, so look-arounds and back-references are not available.
- The server recalculates when it checks or renders, but does not rewrite what another module stores.
