---
title: "Tutorial 4: customise the demo for your customer"
description: "Change the names, stories and titles, then seed again."
sidebar:
  order: 10
---


**Time:** 30 minutes · **Level:** advanced · **You will learn:** to change the demo's data for one customer without touching the platform.

All the demo's data is plain files in `demo/arabic-newsroom`, and the seed reads them at the first `start`:

| File | What it holds |
| --- | --- |
| `cast.json` | the people: key, email, name, role and what they do |
| `stories.json` | the organisation (`organization`, `units`), titles (`press`, `sportPress`), categories (`categories`) and stories (`public` published, `newsroom` proposals, `queue`) |
| `keywords.json` | the keywords |
| `scenes-src.py` → `scenes.json` | the script's scenes, generated from it |
| `AppHost.cs` | the accounts, standing rights and environment variables |

## Steps

1. **Stop** the demo and put the folder on your own branch (`git switch -c customer-x`).
2. **Rename people** in `cast.json`. If you change a `key` or `email`, change the matching account in `AppHost.cs` too.
3. **Change the titles and sections** in `stories.json` (`press`, `units` and `categories`). Each seeded story points at a category defined there.
4. **Add stories**: copy an entry from `public` or `newsroom` and change the title and text. To publish, a story needs a description and a picture with alt text (the SEO check).
5. **Regenerate the scenes** if you changed `scenes-src.py`: `python scenes-src.py`.
6. **Seed again**:
   ```powershell
   .\demo.ps1 reset -Force
   .\demo.ps1 start
   ```
7. **Regenerate the docs pages** (if you want) from the platform folder:
   ```powershell
   python demo\arabic-newsroom\tools\gen-docs.py <docs-root>
   ```

:::caution
`reset -Force` deletes **all** demo data and changes the password. Do not do it an hour before a demo; test your changes the day before.
:::

## Tips

- Change a little each time and run `start`: you learn which edit broke the seed.
- Newsroom stories go through the Elsa workflow, so they take minutes to appear; Content stories appear at once.
- Do not put real customers' names or data in files pushed to a public repository.

Next: [Tutorial 5](/demo/tutorial-5-record/).
