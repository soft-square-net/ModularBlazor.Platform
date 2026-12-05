# ClassDocs

Generates the **App Classes Structure** tree of the Astro docs (`docs/astro-modular-blazor-docs/curved-chasm`):
one page per type, grouped by repository → project → namespace. Each page shows:

- the type's purpose, what it serves and important notes
- its source code, with a GitHub link
- every constructor, property, method, field and event with the same three items, plus
  **Uses** (code units it references) and **Used by** (code units that reference it)

Run it with the script:

```powershell
./docs/generate-class-docs.ps1                    # every repository in docs/class-docs.json
./docs/generate-class-docs.ps1 -Repo Platform -NoRestore
./docs/generate-class-docs.ps1 -Build             # also build the site and print its time and size
```

## Where the text comes from

The pages are never edited by hand. The text comes from the `///` comments in the code:

| Page section | XML doc comment |
| --- | --- |
| Purpose | `<summary>` |
| What it serves | `<serves>` (or `<remarks>` when there is no `<serves>`) |
| Important notes | one `<note>` per note (plus `<remarks>` when `<serves>` is used) |
| Parameters, Returns, Exceptions | `<param>`, `<returns>`, `<exception>` |

`<inheritdoc/>` is followed to the base or interface member. A plain `//` comment right above a declaration is shown as a fallback. Without either, the page says **Not documented yet**.

## Razor components

A component's class is produced by the SDK's Razor source generator, so the tool finds its `.razor` file from the generated code:
- The page shows the whole `.razor` file as the source.
- Members written in `@code` or `@inject` link to their lines in the `.razor` file.
- "Uses" includes the components and services used in the markup.
- Without `///` comments, the first paragraph of the file's first `@* … *@` comment is shown as the purpose.

Keep the Roslyn packages at the version the installed .NET SDK ships (`sdk/<version>/Roslyn`). If they are older, the Razor generator cannot load: the components get no pages, and code that uses them reports compile errors in the log.

## How it works

1. `Program.cs` reads `docs/class-docs.json`, finds each repository's `.csproj` files from its globs, and restores them.
2. `Analyzer.cs` loads them with Roslyn (`MSBuildWorkspace`). It walks every type declared in the project's own files; generated files, `obj/`, `Migrations/` and `*.Designer.cs` are skipped. For each type and member it records:
   - the doc comment XML and the source text
   - every symbol the type or member references, as documentation comment ids (`T:`, `M:`, `P:`, `F:`, `E:`)
3. `Program.cs` writes `tools/ClassDocs/index/<repo>.json`, which holds the repository's types, members and outgoing references.
4. `Renderer.cs` merges every committed index:
   - "Used by" comes from the reverse of all outgoing references.
   - Links resolve across repositories, because a Platform type has the same id in the module that uses it from a package.
   - Types that are not documented (framework, NuGet) are listed as plain text.
5. The renderer writes the pages under `src/content/docs/classes/<repo>/`, an overview page per repository and project, the tree's overview (with doc coverage) and the sidebar group `src/class-docs-sidebar.json`.

The site's `src/routeData.ts` trims that sidebar group on each page to the current repository and project, so the class tree does not repeat in full in every page's HTML.

The class pages are English only. Starlight still renders an Arabic fallback copy of each one. After the build, `src/integrations/class-docs-ar-redirects.mjs` replaces every copy under `/ar/classes/` with a small redirect to the English page; the Arabic overview `/ar/classes/` is kept. That roughly halves the site's size. On Arabic pages, `routeData.ts` also points the tree's links straight at the English pages.

Analyse one repository at a time if you like. The others keep their committed index, but their **Used by** lists only pick up the new repository's references the next time they are regenerated.

## Adding a repository

Add an entry to `docs/class-docs.json`. The root is relative to the Platform repo root, for example `../Module.Organization`. Run the script with `-Repo <Name>`. To point at another checkout for one run, pass `-Root 'Name=path'`.
