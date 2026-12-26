---
title: Tournament public pages and match reports
description: "The anonymous public API, how Module.Site shows tournaments, widgets, kickoff times, match reports, translations and Social drafts."
sidebar:
  label: Public pages and reports
  order: 5
---

## The public API

A tournament is public only while it is published. The anonymous API under `/api/tournament/public` (tenant from the host or
`X-Tenant`) answers only for published tournaments: a draft and an unknown id give the same 404 problem, so nothing leaks. `lang` is
required (`ar`, `en-GB`, ...); `digits=arabic` shows Arabic-Indic digits. Answers are `Cache-Control: no-store`; Module.Site caches by
the `stamp`, which grows with every change to the tournament, its fixtures and each result.

| Route | Returns |
| --- | --- |
| `GET /public/tournaments?lang=&page=&pageSize=` | published tournaments, newest first: id, name, sport, dates, team count |
| `GET /public/tournaments/{id}?lang=&digits=` | `{ name, sport, startsOn, endsOn, stamp, sections }`; `sections` holds finished HTML by name: `teams`, `standings`, `fixtures`, `bracket`, and `scorers` when a goal exists; scheduled matches are listed in `matches` |
| `GET /public/tournaments/{id}/teams/{teamId}?lang=&digits=` | a team's place in its table, its squad and its matches, as HTML, plus `squad: [{ name, shirtNumber, position }]` (names only) |
| `GET /public/tournaments/{id}/matches/{number}?lang=&digits=` | one match with `homeScore`, `awayScore`, `kickoffAt`, `stamp`, `html` (score, extra time, penalties, report link, goals and cards by minute, and line-ups) and `lineups: { home, away }`; 404 for a draft, an unknown number, a bye or a match whose teams are not known |
| `GET /public/matches?page=&pageSize=` | for the sitemap: each published tournament with `numbers` of its matches that have a page and its `teams` ids |
| `GET /public/tournaments/{id}/widgets/{standings\|next\|scorers}?lang=&limit=&team=&digits=` | `{ html, stamp }` for Module.Widgets; `limit` 1 to 20; `next` is the next matches not yet played; 404 when there is nothing |
| `GET /public/reports/{reportPublicId}/match?lang=` | `{ tournamentId, tournamentName, matchId, home, away, homeScore, awayScore, kickoffAt }` for the match that links that post; 404 otherwise |

The HTML follows the Widgets convention: every value is HTML-encoded, there is no script, `style`, event handler or link, names are
in `<bdi>`, tables use `scope`, classes start with `tournament-*` for Site to style, and the bracket is rounds as columns (a flex
row, not SVG), which mirror by themselves in right-to-left. On the tournament page each match is `<li id="match-{number}">`, so
`/tournaments/{id}#match-7` points at it.

## On the public site

Module.Site shows `/{lang}/tournaments`, `/{lang}/tournaments/{id}` and `.../teams/{teamId}` from these routes: set
`Site:Tournaments:Enabled=true` in the Site host (see Site's README; the Site change is Module.Site PR #37). Site writes one schema.org
`SportsEvent` per scheduled match with two known teams into the tournament page's JSON-LD, and shows a match on a report page. Team
pages are in the SEO sitemap. Whether a live Site host was pointed at these routes was not checked here.

## Kickoff

`PUT /api/tournament/tournaments/{id}/matches/{matchId}/kickoff` with `{ version, kickoffAt }` (UTC, null unschedules, `tournament.score`,
a bye cannot be scheduled). The Results page labels the field "UTC". A changed kickoff changes the page's `stamp`.

## Match reports

A match report is a Content post of any kind, and the match keeps its **public id** (`reportPublicId`).
`PUT .../matches/{matchId}/report` `{ version, publicId }` links it, or unlinks it with an empty id (a match needs a result first, and an id is letters,
digits, `-` and `_`, at most 64). Taking the result back drops the link. The public pages look each linked post up anonymously through
the gateway (`GET {Tournament:ApiBaseUrl}/api/content/public/{publicId}?culture=`, tenant in `X-Tenant`) and show a **Match report**
link (`تقرير المباراة`) when the post is published and its canonical path is an `https://` address or a site path. A failure, a slow answer
(`Tournament:RequestTimeoutSeconds`) or an empty `Tournament:ApiBaseUrl` (the default) leaves the link out, and the page still answers.
One page looks up 60 reports at most. Linking sends `tournament.report-changed.v1`.

- **Create report.** On the Results page, a finished match without a report has **Create report**. It opens Content's new-post form
  with the kind `post.match-report` (from DynamicFields' starter library; the tenant must have it) and a title made of the result, such as
  "Al Ahly 2-1 Masry". After saving, "Back, with this post's id" returns to Results with the id filled in, and **Link report** links it. Needs
  Module.Content in the same app.
- **Draft reports made for you.** Under **Match reports** on the Tournaments page, switch it on and choose the Content category
  (`PUT /tournaments/{id}/report-settings`, `tournament.manage`; the list comes from Content). Saving a result on the **Results page** then makes
  a `post.match-report` draft as the person who saved it, in their own rights, and links it. Nothing is published. It is off by default,
  results entered through the API alone make no report (the page does it), a match with a report gets no second one, and if Content refuses
  or is missing the result is still saved with a warning.
- **Translation.** The module has none of its own. The report is a Content post and Content keeps translations per language, so add the
  translation to the post; the match's link is to the post, not a language. Readers ask with `?culture=` on the post's public address (there
  is no `?lang=`). A translation into the post's own language is never served. Checked in the Arabic demo in December 2026 with `?culture=fr`.
- **Social.** The module posts nothing itself. A published report is a Content story, so Module.Social's rules turn it into a **draft**
  post that a person with `social.publish` reviews and sends; put reports in their own Content section or category and filter the rule by it. Not
  built by choice: automatic reports on results, and Social drafts straight from `tournament.result-recorded.v1`.
