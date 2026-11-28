# MudTail Knowledge Base: Index

MudTail is a Material-style UI framework built with Tailwind v4 tokens, SCSS, vanilla JavaScript and GSAP. It serves the Blazor WASM modular client (news, sports and art sites, plus the admin app).

Each file below covers one topic and stands on its own, so it can go into its own Claude Project. Every file has the same four sections:

1. Architectural decisions and business logic
2. Working code and configuration
3. Bugs fixed and edge cases to avoid
4. Pending tasks and next steps

| # | File | Topic |
| --- | --- | --- |
| 01 | [01-architecture-and-build.md](01-architecture-and-build.md) | Library vs demo, folder layout, Vite modes and build outputs, package.json exports, tests, environment gotchas |
| 02 | [02-design-tokens-scss-tailwind-rtl.md](02-design-tokens-scss-tailwind-rtl.md) | Theme tokens, Tailwind preset, SCSS partials, unlayered CSS in the Blazor host, RTL, grid, Arabic typography |
| 03 | [03-i18n-arabic-numerals.md](03-i18n-arabic-numerals.md) | `t()` / locales / plurals, the Arabic pack, Arabic-Indic digits, the demo localizer |
| 04 | [04-editorial-site-components-and-behaviours.md](04-editorial-site-components-and-behaviours.md) | News and sport components, the `data-mud` behaviours and `autoInit`, the stat hero, PublicLayout |
| 05 | [05-ui-components-forms-loading-tree.md](05-ui-components-forms-loading-tree.md) | Basics, form controls, MudEditForm, loading and progress, MudTreeView |
| 06 | [06-datatable-ardalis-efcore-api.md](06-datatable-ardalis-efcore-api.md) | MudDataTable, `PaginationFilter.Filters`, Ardalis `SearchBy` / `FilterBy` on EF Core, CRUD round-trip |
| 07 | [07-image-editor-recipes-media-api.md](07-image-editor-recipes-media-api.md) | MudImageEditor, upload modes, recipes, and the Media host module endpoints and entities |
| 08 | [08-muddock-ide-layout.md](08-muddock-ide-layout.md) | MudDock docking layout, keyed rendering, Blazor root-component panels |
| 09 | [09-blazor-interop-and-layouts-default.md](09-blazor-interop-and-layouts-default.md) | `mudtail.blazor.js` lifecycle and `create()` table, the Layouts.Default shared runtime |
| 10 | [10-plugin-system.md](10-plugin-system.md) | Plugins: define / use / load / remove, ctx, Tailwind CLI, Blazor functions, the countdown sample |
| 11 | [11-gsap-animator-studio.md](11-gsap-animator-studio.md) | The Animator plugin: scene format, Studio, player, full and player-only builds |
| 12 | [12-demo-showcase-app.md](12-demo-showcase-app.md) | The demo app: routing, page registry and template, sidebar, Theme Studio, entry pages |

**Not covered here:**
- Auth, the Platform repositories and Content Designer belong to the wider ModularBlazor project, not to MudTail.
- File 06 covers MudTail's only EF Core and API work; file 07 covers the Media API.
