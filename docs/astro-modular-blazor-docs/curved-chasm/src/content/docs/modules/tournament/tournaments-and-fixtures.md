---
title: Tournament teams, tournaments and fixtures
description: "Sport profiles, teams, rosters and squads, tournaments and participants, and the league, knockout and group fixture generators."
sidebar:
  label: Tournaments and fixtures
  order: 3
---

## The model

- **Sport profile** (a code table, not a database table): the scoring unit, whether a draw is allowed, points for a win, draw
  and loss, extra time and penalties, and the side size, bench size and substitution limit used by line-ups. Football is the
  default (3, 1, 0, extra time, penalties). Basketball, handball, volleyball, tennis and "other" exist. `GET /tournaments/sports`
  lists them.
- **Team**: Arabic name (required), English name and a short name, shared by all the tenant's tournaments. A team that takes
  part in a tournament cannot be deleted; its roster goes with it.
- **Player**: a person on a team's roster with an Arabic name (required), English name, shirt number (0 to 99, unique in the
  roster) and position (`goalkeeper`, `defender`, `midfielder`, `forward`, or none). A roster holds at most 60. Nothing else
  is stored on purpose (no birth date, photo or contact data), because players are real people and some are children. The
  Teams page opens a roster with a form per player and a **paste a list** import (one player per line: Arabic name, English name,
  number, position; Arabic or English position words; comma, semicolon or tab; all or none).
- **Squad**: the roster players a team brings to one tournament, with an optional shirt number for that tournament only. Names
  only, at most 60, saved as a whole (PUT replaces it). It appears on the public team page and in its SportsTeam data.
- **Tournament** (`Competition` in code): one edition, with dates, sport, participating teams and a published flag. A draft by
  default. Publishing needs at least two teams, and a published tournament keeps its teams and its sport.

Every change checks a `version`; a stale one is a 409.

## Fixtures

`Core/Fixtures/FixtureGenerator.cs` plans fixtures from the teams in seed order (the order they were added; an optional shuffle
number gives a repeatable random draw). It has no database, and its rules are property-tested for 2 to 33 teams.

- **League** (`league`): the circle method; everyone plays everyone once per leg, nobody twice in a round, home and away stay
  within 2 of each other; `legs: 2` repeats the pairings with sides swapped.
- **Knockout**: a bracket in standard seed order (seeds 1 and 2 meet only in the final), byes for the best seeds when the count is
  not a power of two, one or two legs per tie, and a single-match final. Later rounds say `winner:<tie>`.
- **Groups, then knockout** (`groups-knockout`): a snake draw into groups, a round robin in each, then a bracket seeded rank by
  rank (`group:A:1`, `group:B:1`, ..., `group:A:2`) so a group's teams do not meet again in the first round.
- `thirdPlace: true` (knockout or groups-knockout, at least 4 teams in the knockout) adds a match between the two losing
  semi-finalists before the final, with the sources `loser:{tie}`.
- `awayGoals: true` (two-leg knockout only) decides a level aggregate by away goals first; the stage keeps the rule, so changing
  the request later does not change a saved plan.

The plan is saved as `stages` and `matches`; matches carry a team or a source until earlier matches decide it. Saving
replaces the earlier plan and is refused while the tournament is published or while any result exists. While fixtures exist the
participants cannot change. The **Fixtures** page previews the plan (`POST .../fixtures/preview` with `format`, `legs`,
`groupCount`, `advancing`, `shuffleSeed`) before saving it (`PUT .../fixtures` with the tournament `version`).

## Publishing

`POST /tournaments/{id}/publish` and `/unpublish` send `tournament.tournament-published.v1` and `...-unpublished.v1` in the same
save. Only published tournaments appear in the public API; see [Public pages and reports](/modules/tournament/public-and-reports/).
